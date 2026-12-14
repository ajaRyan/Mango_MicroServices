using Mango.Service.OrderApi.Data;
using Mango.Service.OrderApi.Models;
using Mango.Service.OrderApi.Models.Dto;
using Mango.Service.OrderApi.Services.IServices;
using Mango.Service.OrderApi.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Mango.Service.OrderApi.Controllers
{
    [Route("api/orderApi")]
    [ApiController]
    public class OrderController : ControllerBase
    {
        private readonly ResponsesDto _response;
        private readonly IProductService _productService;
        private readonly ICartService _cartService;
        private readonly ICouponService _couponService;
        private readonly ApplicationDbContext _db;
        public OrderController(
            IProductService productService,
            ICartService cartService,
            ICouponService couponService,
            ApplicationDbContext db)
        {
            _db = db;
            _response = new();
            _productService = productService;
            _cartService = cartService;
            _couponService = couponService;
        }

        private string? GetCallerUserId() =>
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        [Authorize]
        [HttpGet("GetOrders")]
        public async Task<ActionResult<ResponsesDto>> Gets([FromQuery] string? userId = "")
        {
            try
            {
                IEnumerable<OrderHeader> OrderObj = new List<OrderHeader>();
                if (User.IsInRole(SD.RoleAdmin))
                {
                    var query = _db.OrderHeader.AsNoTracking().Include(u => u.OrderDetails).AsQueryable();
                    if (!string.IsNullOrWhiteSpace(userId))
                    {
                        query = query.Where(u => u.UserId == userId);
                    }
                    OrderObj = await query.OrderByDescending(u => u.OrderHeaderId).ToListAsync();
                }
                else
                {
                    var callerUserId = GetCallerUserId();
                    if (string.IsNullOrWhiteSpace(callerUserId) ||
                        (!string.IsNullOrWhiteSpace(userId) && !string.Equals(userId, callerUserId, StringComparison.Ordinal)))
                    {
                        _response.IsSuccess = false;
                        _response.Message = "You are not authorized to access this resource.";
                        return StatusCode(StatusCodes.Status403Forbidden, _response);
                    }
                    OrderObj = await _db.OrderHeader
                        .AsNoTracking()
                        .Include(u => u.OrderDetails)
                        .Where(u => u.UserId == callerUserId)
                        .OrderByDescending(u => u.OrderHeaderId)
                        .ToListAsync();
                }
                _response.Result = OrderObj.Select(o => o.ToDto()).ToList();
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }


        [Authorize]
        [HttpGet("GetOrder/{orderId:int}")]
        public async Task<ActionResult<ResponsesDto>> Get(int orderId)
        {
            try
            {
                OrderHeader? OrderObj = await _db.OrderHeader
                    .AsNoTracking()
                    .Include(u => u.OrderDetails)
                    .FirstOrDefaultAsync(u => u.OrderHeaderId == orderId);
                if (OrderObj == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order not found.";
                    return Ok(_response);
                }
                var callerUserId = GetCallerUserId();
                if (!User.IsInRole(SD.RoleAdmin) &&
                    (string.IsNullOrWhiteSpace(callerUserId) || !string.Equals(OrderObj.UserId, callerUserId, StringComparison.Ordinal)))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to access this order.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }
                _response.Result = OrderObj.ToDto();
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }

        [Authorize]
        [HttpPost("CreateOrder")]
        public async Task<ActionResult<ResponsesDto>> CreateOrder([FromBody] ShoppingCartDto cartDto)
        {
            try
            {
                var callerUserId = GetCallerUserId();
                if (string.IsNullOrWhiteSpace(callerUserId))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Unauthorized.";
                    return Unauthorized(_response);
                }

                if (cartDto.CartHeader != null &&
                    !string.IsNullOrWhiteSpace(cartDto.CartHeader.UserId) &&
                    !string.Equals(cartDto.CartHeader.UserId, callerUserId, StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to create an order for another user.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                // Fetch authoritative cart and product prices in parallel to avoid sequential round-trips
                var cartTask = _cartService.GetCartAsync(callerUserId);
                var productsTask = _productService.GetProducts();
                await Task.WhenAll(cartTask, productsTask);

                ShoppingCartDto? authoritativeCart = cartTask.Result;
                if (authoritativeCart?.CartDetails == null || !authoritativeCart.CartDetails.Any())
                {
                    _response.IsSuccess = false;
                    _response.Message = "Shopping cart is empty.";
                    return Ok(_response);
                }

                var selectedIds = cartDto.SelectedCartDetailsIds?
                    .Where(id => id > 0)
                    .Distinct()
                    .ToHashSet();

                var itemsToCheckout = selectedIds is { Count: > 0 }
                    ? authoritativeCart.CartDetails.Where(d => selectedIds.Contains(d.CartDetailsId)).ToList()
                    : authoritativeCart.CartDetails.ToList();

                if (itemsToCheckout.Count == 0)
                {
                    _response.IsSuccess = false;
                    _response.Message = "No valid cart items were selected for checkout.";
                    return Ok(_response);
                }

                var products = productsTask.Result.ToDictionary(p => p.ProductId);
                if (itemsToCheckout.Any(item => !products.ContainsKey(item.ProductId)))
                {
                    products = (await _productService.GetProducts(forceRefresh: true)).ToDictionary(p => p.ProductId);
                }
                if (products.Count == 0)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Unable to verify product prices. Please try again.";
                    return Ok(_response);
                }

                var orderDetailsDto = new List<OrderDetailsDto>();
                var checkedOutCartDetailsIds = new List<int>();
                double subtotal = 0;

                foreach (var item in itemsToCheckout)
                {
                    if (item.Count <= 0)
                    {
                        _response.IsSuccess = false;
                        _response.Message = "Cart contains an invalid item quantity.";
                        return Ok(_response);
                    }

                    if (!products.TryGetValue(item.ProductId, out var product))
                    {
                        _response.IsSuccess = false;
                        _response.Message = $"Product {item.ProductId} is no longer available.";
                        return Ok(_response);
                    }

                    orderDetailsDto.Add(new OrderDetailsDto
                    {
                        ProductId = product.ProductId,
                        ProductName = product.ProductName,
                        ProductPrice = product.Price,
                        Count = item.Count,
                        Product = product
                    });

                    checkedOutCartDetailsIds.Add(item.CartDetailsId);
                    subtotal += item.Count * product.Price;
                }

                // Verify coupon discount server-side against CouponAPI
                double discount = 0;
                string? appliedCouponCode = null;
                var cartCouponCode = authoritativeCart.CartHeader?.CouponCode;
                if (!string.IsNullOrWhiteSpace(cartCouponCode))
                {
                    var coupon = await _couponService.GetCouponAsync(cartCouponCode);
                    if (coupon != null && !string.IsNullOrWhiteSpace(coupon.CouponCode) && subtotal >= coupon.MinDiscount)
                    {
                        discount = coupon.DiscountAmount;
                        appliedCouponCode = coupon.CouponCode;
                    }
                }

                double orderTotal = Math.Max(0, subtotal - discount);

                // Reuse existing PENDING order if the cart snapshot is identical (server-side double-click / retry protection)
                var existingPending = await _db.OrderHeader
                    .Include(o => o.OrderDetails)
                    .Where(o => o.UserId == callerUserId && o.Status == SD.Status_Pending)
                    .OrderByDescending(o => o.OrderHeaderId)
                    .FirstOrDefaultAsync();

                if (existingPending != null && IsSameOrderSnapshot(existingPending, appliedCouponCode, discount, orderTotal, orderDetailsDto))
                {
                    existingPending.Name = cartDto.CartHeader?.Name;
                    existingPending.Phone = cartDto.CartHeader?.Phone;
                    existingPending.Email = cartDto.CartHeader?.Email;
                    await _db.SaveChangesAsync();

                    await _cartService.RemoveCartItemsAsync(checkedOutCartDetailsIds);

                    _response.Result = existingPending.ToDto();
                    _response.Message = "Order Created";
                    return Ok(_response);
                }

                var orderHeaderDto = new OrderHeaderDto
                {
                    UserId = callerUserId,
                    CouponCode = appliedCouponCode,
                    Discount = discount,
                    OrderTotal = orderTotal,
                    Name = cartDto.CartHeader?.Name,
                    Phone = cartDto.CartHeader?.Phone,
                    Email = cartDto.CartHeader?.Email,
                    OrderTime = DateTime.UtcNow,
                    Status = SD.Status_Pending,
                    OrderDetails = orderDetailsDto
                };

                var orderHeader = orderHeaderDto.ToEntity();
                await _db.OrderHeader.AddAsync(orderHeader);
                await _db.SaveChangesAsync();

                await _cartService.RemoveCartItemsAsync(checkedOutCartDetailsIds);

                orderHeaderDto.OrderHeaderId = orderHeader.OrderHeaderId;

                _response.Result = orderHeaderDto;
                _response.Message = "Order Created";

            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }

        [Authorize]
        [HttpPost("CreateStripeSession")]
        public async Task<ActionResult<ResponsesDto>> CreateStripeSession(StripeRequestDto stripeRequestDto)
        {
            try
            {
                var callerUserId = GetCallerUserId();
                if (string.IsNullOrWhiteSpace(callerUserId))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Unauthorized.";
                    return Unauthorized(_response);
                }

                if (stripeRequestDto?.OrderHeader == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Invalid order reference.";
                    return Ok(_response);
                }

                // Always load authoritative order and line items from database
                OrderHeader? orderHeader = await _db.OrderHeader
                    .Include(u => u.OrderDetails)
                    .FirstOrDefaultAsync(u => u.OrderHeaderId == stripeRequestDto.OrderHeader.OrderHeaderId);
                if (orderHeader == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order not found.";
                    return Ok(_response);
                }

                if (!User.IsInRole(SD.RoleAdmin) &&
                    !string.Equals(orderHeader.UserId, callerUserId, StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to access this order.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                // Prevent creating a second payment session for an already-approved order
                if (string.Equals(orderHeader.Status, SD.Status_Approved, StringComparison.OrdinalIgnoreCase))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order has already been paid.";
                    return Ok(_response);
                }

                if (string.IsNullOrWhiteSpace(Stripe.StripeConfiguration.ApiKey))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Stripe secret key is not configured. Order was created in pending local mode.";
                    return Ok(_response);
                }

                if (!Stripe.StripeConfiguration.ApiKey.StartsWith("sk_test_", StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Only Stripe sandbox test keys (sk_test_) are permitted.";
                    return Ok(_response);
                }

                if (orderHeader.OrderDetails == null || !orderHeader.OrderDetails.Any())
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order has no items.";
                    return Ok(_response);
                }

                var options = new Stripe.Checkout.SessionCreateOptions
                {
                    SuccessUrl = stripeRequestDto.ApprovedUrl,
                    CancelUrl = stripeRequestDto.CancelUrl,
                    LineItems = new List<Stripe.Checkout.SessionLineItemOptions>(),
                    Mode = "payment",
                };

                // Look up product images from ProductApi so Stripe Checkout displays product thumbnails
                Dictionary<int, string> productImagesById = new();
                try
                {
                    var products = await _productService.GetProducts();
                    foreach (var p in products)
                    {
                        if (!string.IsNullOrWhiteSpace(p.ImageUrl) &&
                            Uri.TryCreate(p.ImageUrl, UriKind.Absolute, out var imgUri) &&
                            (imgUri.Scheme == Uri.UriSchemeHttps || imgUri.Scheme == Uri.UriSchemeHttp))
                        {
                            productImagesById[p.ProductId] = p.ImageUrl;
                        }
                    }
                }
                catch
                {
                    // Non-fatal: Stripe Checkout still works without thumbnails
                }

                // Build Stripe LineItems exclusively from database OrderDetails
                foreach (var item in orderHeader.OrderDetails)
                {
                    var productData = new SessionLineItemPriceDataProductDataOptions
                    {
                        Name = item.ProductName,
                    };
                    if (productImagesById.TryGetValue(item.ProductId, out var imageUrl))
                    {
                        productData.Images = new List<string> { imageUrl };
                    }

                    var sessionLineItem = new SessionLineItemOptions
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            UnitAmount = (long)Math.Round(item.ProductPrice * 100),
                            Currency = "usd",
                            ProductData = productData
                        },
                        Quantity = item.Count
                    };
                    options.LineItems.Add(sessionLineItem);
                }

                if (orderHeader.Discount > 0 && !string.IsNullOrWhiteSpace(orderHeader.CouponCode))
                {
                    options.Discounts = new List<SessionDiscountOptions>
                    {
                        new SessionDiscountOptions
                        {
                            Coupon = orderHeader.CouponCode
                        }
                    };
                }

                var service = new SessionService();
                Session session = service.Create(options);

                stripeRequestDto.StripeSessionUrl = session.Url;
                stripeRequestDto.StripeSessionId = session.Id;
                orderHeader.StripeSessionId = session.Id;
                await _db.SaveChangesAsync();

                _response.Result = stripeRequestDto;
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }

        [Authorize]
        [HttpPost("ValidateStripeSession/{orderHeaderId:int}")]
        public async Task<ActionResult<ResponsesDto>> ValidateStripeSession(int orderHeaderId)
        {
            try
            {
                var callerUserId = GetCallerUserId();
                if (string.IsNullOrWhiteSpace(callerUserId))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Unauthorized.";
                    return Unauthorized(_response);
                }

                OrderHeader? orderHeader = await _db.OrderHeader.FirstOrDefaultAsync(u => u.OrderHeaderId == orderHeaderId);
                if (orderHeader == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order or Stripe session not found.";
                    return Ok(_response);
                }

                if (!User.IsInRole(SD.RoleAdmin) &&
                    !string.Equals(orderHeader.UserId, callerUserId, StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to access this order.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                // Idempotent refresh: if order is already APPROVED, return success without re-querying Stripe
                if (string.Equals(orderHeader.Status, SD.Status_Approved, StringComparison.OrdinalIgnoreCase))
                {
                    _response.IsSuccess = true;
                    _response.Message = "Order is already approved.";
                    _response.Result = orderHeader.ToDto();
                    return Ok(_response);
                }

                if (string.IsNullOrWhiteSpace(Stripe.StripeConfiguration.ApiKey))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Stripe secret key is not configured.";
                    return Ok(_response);
                }

                if (!Stripe.StripeConfiguration.ApiKey.StartsWith("sk_test_", StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Only Stripe sandbox test keys (sk_test_) are permitted.";
                    return Ok(_response);
                }

                if (string.IsNullOrWhiteSpace(orderHeader.StripeSessionId))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order or Stripe session not found.";
                    return Ok(_response);
                }

                var service = new SessionService();
                Session session = service.Get(orderHeader.StripeSessionId);

                var paymentIntentService = new PaymentIntentService();
                PaymentIntent paymentIntent = paymentIntentService.Get(session.PaymentIntentId);

                if (string.Equals(paymentIntent.Status, "succeeded", StringComparison.OrdinalIgnoreCase))
                {
                    orderHeader.Status = SD.Status_Approved;
                    orderHeader.PaymentIntentId = paymentIntent.Id;
                    await _db.SaveChangesAsync();

                    _response.Result = orderHeader.ToDto();
                }
                else
                {
                    _response.IsSuccess = false;
                    _response.Message = $"Payment status: {paymentIntent.Status}";
                }
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }

        [Authorize]
        [HttpPost("CancelOrder/{orderId:int}")]
        public async Task<ActionResult<ResponsesDto>> CancelUnpaidOrder(int orderId)
        {
            try
            {
                var callerUserId = GetCallerUserId();
                if (string.IsNullOrWhiteSpace(callerUserId))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Unauthorized.";
                    return Unauthorized(_response);
                }

                OrderHeader? orderHeader = await _db.OrderHeader.FirstOrDefaultAsync(u => u.OrderHeaderId == orderId);
                if (orderHeader == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order Not Found";
                    return Ok(_response);
                }

                if (!User.IsInRole(SD.RoleAdmin) &&
                    !string.Equals(orderHeader.UserId, callerUserId, StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to cancel this order.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                if (!string.Equals(orderHeader.Status, SD.Status_Pending, StringComparison.OrdinalIgnoreCase))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Only unpaid orders can be cancelled here.";
                    return Ok(_response);
                }

                orderHeader.Status = SD.Status_Cancelled;
                _db.OrderHeader.Update(orderHeader);
                await _db.SaveChangesAsync();
                _response.Result = orderHeader.ToDto();
                _response.Message = "Order has been cancelled.";
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }

        [Authorize(Roles = SD.RoleAdmin)]
        [HttpPost("UpdateOrderStatus/{orderId:int}")]
        public async Task<ActionResult<ResponsesDto>> UpdateOrderStatus(int orderId, [FromBody] string newStatus)
        {
            try
            {
                OrderHeader? orderHeader = await _db.OrderHeader.FirstOrDefaultAsync(u => u.OrderHeaderId == orderId);
                if (orderHeader != null)
                {
                    if (newStatus == SD.Status_Cancelled)
                    {
                        if (!string.IsNullOrWhiteSpace(orderHeader.PaymentIntentId) &&
                            !string.IsNullOrWhiteSpace(Stripe.StripeConfiguration.ApiKey))
                        {
                            var option = new RefundCreateOptions()
                            {
                                Reason = RefundReasons.RequestedByCustomer,
                                PaymentIntent = orderHeader.PaymentIntentId
                            };
                            var service = new RefundService();
                            Refund refund = service.Create(option);

                            orderHeader.Status = SD.Status_Refund;
                        }
                        else
                        {
                            orderHeader.Status = SD.Status_Cancelled;
                        }
                    }
                    else
                    {
                        orderHeader.Status = newStatus;
                    }
                    _db.OrderHeader.Update(orderHeader);
                    await _db.SaveChangesAsync();
                    _response.Result = orderHeader.ToDto();
                }
                else
                {
                    _response.IsSuccess = false;
                    _response.Message = "Order Not Found";
                    return Ok(_response);
                }
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }
        private static bool IsSameOrderSnapshot(
            OrderHeader existing,
            string? couponCode,
            double discount,
            double orderTotal,
            List<OrderDetailsDto> incomingDetails)
        {
            if (!string.Equals(existing.CouponCode ?? string.Empty, couponCode ?? string.Empty, StringComparison.OrdinalIgnoreCase) ||
                Math.Abs(existing.Discount - discount) > 0.001 ||
                Math.Abs(existing.OrderTotal - orderTotal) > 0.001)
            {
                return false;
            }

            var existingItems = (existing.OrderDetails ?? Enumerable.Empty<OrderDetails>())
                .OrderBy(d => d.ProductId)
                .Select(d => (d.ProductId, d.Count, Price: Math.Round(d.ProductPrice, 2)))
                .ToList();

            var incomingItems = incomingDetails
                .OrderBy(d => d.ProductId)
                .Select(d => (d.ProductId, d.Count, Price: Math.Round(d.ProductPrice, 2)))
                .ToList();

            return existingItems.SequenceEqual(incomingItems);
        }
    }
}
