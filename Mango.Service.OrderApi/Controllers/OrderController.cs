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
        private readonly ApplicationDbContext _db;
        public OrderController(IProductService productService, ApplicationDbContext db)
        {
            _db = db;
            _response = new();
            _productService = productService;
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
                    var query = _db.OrderHeader.Include(u => u.OrderDetails).AsQueryable();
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
                OrderHeader? OrderObj = await _db.OrderHeader.Include(u => u.OrderDetails).FirstOrDefaultAsync(u => u.OrderHeaderId == orderId);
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

                var orderHeaderDto = cartDto.CartHeader.ToOrderHeaderDto();
                orderHeaderDto.UserId = callerUserId;
                var orderDetailsDto = cartDto.CartDetails.Select(d => d.ToOrderDetailsDto()).ToList();

                orderHeaderDto.OrderTime = DateTime.Now;
                orderHeaderDto.Status = SD.Status_Pending;
                orderHeaderDto.OrderDetails = orderDetailsDto;

                var orderHeader = orderHeaderDto.ToEntity();
                await _db.OrderHeader.AddAsync(orderHeader);
                await _db.SaveChangesAsync();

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

                OrderHeader? orderHeader = await _db.OrderHeader.FirstOrDefaultAsync(u => u.OrderHeaderId == stripeRequestDto.OrderHeader.OrderHeaderId);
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

                if (string.IsNullOrWhiteSpace(Stripe.StripeConfiguration.ApiKey))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Stripe secret key is not configured. Order was created in pending local mode.";
                    return Ok(_response);
                }

                var options = new Stripe.Checkout.SessionCreateOptions
                {
                    SuccessUrl = stripeRequestDto.ApprovedUrl,
                    CancelUrl = stripeRequestDto.CancelUrl,
                    LineItems = new List<Stripe.Checkout.SessionLineItemOptions>(),
                    Mode = "payment",

                };

                var DiscountsObj = new List<SessionDiscountOptions>
                {
                    new SessionDiscountOptions
                    {
                        Coupon = stripeRequestDto.OrderHeader.CouponCode
                    }
                };

                foreach (var item in stripeRequestDto.OrderHeader.OrderDetails)
                {
                    var sessionLineItem = new SessionLineItemOptions
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            UnitAmount = (long)(item.ProductPrice * 100),
                            Currency = "usd",
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = item.ProductName,
                            }
                        },
                        Quantity = item.Count
                    };
                    options.LineItems.Add(sessionLineItem);

                }
                if (stripeRequestDto.OrderHeader.Discount > 0)
                {
                    options.Discounts = DiscountsObj;
                }

                var service = new SessionService();
                Session session = service.Create(options);

                stripeRequestDto.StripeSessionUrl = session.Url;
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

                if (string.IsNullOrWhiteSpace(Stripe.StripeConfiguration.ApiKey))
                {
                    _response.IsSuccess = false;
                    _response.Message = "Stripe secret key is not configured.";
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
    }
}
