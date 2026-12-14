using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Mango.Web.Controllers
{
    [Authorize]
    public class CartController : Controller
    {
        private readonly IShoppingCartService _cartService;
        private readonly IOrderService _orderService;
        private readonly IConfiguration _configuration;
        private readonly ITokenProvider _tokenProvider;
        public CartController(
            IShoppingCartService cartService,
            IOrderService orderService,
            IConfiguration configuration,
            ITokenProvider tokenProvider)
        {
            _cartService = cartService;
            _orderService = orderService;
            _configuration = configuration;
            _tokenProvider = tokenProvider;
        }
        [HttpGet]
        public async Task<IActionResult> CartIndex()
        {
            var cartResult = await LoadCartForCurrentUserAsync();
            if (cartResult.IsUnauthorized)
            {
                return await RedirectToLoginForExpiredSessionAsync();
            }
            if (!cartResult.IsSuccess)
            {
                ViewBag.CartLoadError = cartResult.ErrorMessage ?? "Unable to load your shopping cart.";
                TempData["Error"] = ViewBag.CartLoadError;
            }
            return View(cartResult.Cart);
        }

        public async Task<IActionResult> Confirmation(int orderId)
        {
            if (orderId <= 0)
            {
                TempData["Error"] = "Invalid order reference.";
                return RedirectToAction(nameof(CartIndex));
            }

            var response = await _orderService.ValidateStripeSessionAsync(orderId);
            if (response?.StatusCode == HttpStatusCode.Unauthorized)
            {
                return await RedirectToLoginForExpiredSessionAsync();
            }

            if (response is { IsSuccess: true, Result: not null })
            {
                string? responseToString = Convert.ToString(response.Result);
                OrderHeaderDto? orderHeader = string.IsNullOrWhiteSpace(responseToString)
                    ? null
                    : JsonConvert.DeserializeObject<OrderHeaderDto>(responseToString);
                if (orderHeader != null &&
                    string.Equals(orderHeader.Status, SD.Status_Approved, StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Success"] = string.IsNullOrWhiteSpace(response.Message)
                        ? "Payment confirmed."
                        : response.Message;
                    return View(orderId);
                }
            }

            TempData["Error"] = response?.Message ?? "Payment could not be verified. Please try again from your Unpaid orders.";
            return RedirectToAction("OrderDetails", "Order", new { id = orderId });
        }
        [HttpGet]
        public async Task<IActionResult> CartCheckOut([FromQuery] List<int>? selectedIds)
        {
            var cartResult = await LoadCartForCurrentUserAsync();
            if (cartResult.IsUnauthorized)
            {
                return await RedirectToLoginForExpiredSessionAsync();
            }
            if (!cartResult.IsSuccess)
            {
                TempData["Error"] = cartResult.ErrorMessage ?? "Unable to load your shopping cart for checkout.";
                return RedirectToAction(nameof(CartIndex));
            }
            if (!cartResult.Cart.CartDetails.Any())
            {
                TempData["Error"] = "Your shopping cart is empty.";
                return RedirectToAction(nameof(CartIndex));
            }

            var cart = cartResult.Cart;
            if (selectedIds is { Count: > 0 })
            {
                var idSet = selectedIds.Where(id => id > 0).Distinct().ToHashSet();
                var filtered = cart.CartDetails.Where(d => idSet.Contains(d.CartDetailsId)).ToList();
                if (filtered.Count == 0)
                {
                    TempData["Error"] = "Please select at least one item to check out.";
                    return RedirectToAction(nameof(CartIndex));
                }

                double fullSubtotal = cart.CartDetails.Sum(d => (d.Product?.Price ?? 0) * d.Count);
                double selectedSubtotal = filtered.Sum(d => (d.Product?.Price ?? 0) * d.Count);
                cart.CartDetails = filtered;
                cart.SelectedCartDetailsIds = filtered.Select(d => d.CartDetailsId).ToList();

                // Adjust displayed total for selected items (OrderApi verifies exact coupon rules server-side)
                double discount = cart.CartHeader.Discount;
                if (discount > 0 && selectedSubtotal < fullSubtotal && selectedSubtotal < discount)
                {
                    discount = 0;
                    cart.CartHeader.Discount = 0;
                }
                cart.CartHeader.CartTotal = Math.Max(0, selectedSubtotal - discount);
            }
            else
            {
                cart.SelectedCartDetailsIds = cart.CartDetails.Select(d => d.CartDetailsId).ToList();
            }

            return View(cart);
        }
        [HttpPost]
        [ActionName("CartCheckOut")]
        public async Task<IActionResult> CartCheckOut(ShoppingCartDto cartDto, List<int>? selectedIds)
        {
            var cartResult = await LoadCartForCurrentUserAsync();
            if (cartResult.IsUnauthorized)
            {
                return await RedirectToLoginForExpiredSessionAsync();
            }
            if (!cartResult.IsSuccess)
            {
                TempData["Error"] = cartResult.ErrorMessage ?? "Unable to load your shopping cart for checkout.";
                return RedirectToAction(nameof(CartIndex));
            }
            ShoppingCartDto cart = cartResult.Cart;
            if (!cart.CartDetails.Any())
            {
                TempData["Error"] = "Your shopping cart is empty.";
                return RedirectToAction(nameof(CartIndex));
            }

            var effectiveSelectedIds = (selectedIds is { Count: > 0 } ? selectedIds : cartDto.SelectedCartDetailsIds)?
                .Where(id => id > 0)
                .Distinct()
                .ToList();

            if (effectiveSelectedIds is { Count: > 0 } &&
                !cart.CartDetails.Any(d => effectiveSelectedIds.Contains(d.CartDetailsId)))
            {
                TempData["Error"] = "Selected cart items are no longer available.";
                return RedirectToAction(nameof(CartIndex));
            }

            // Send only contact fields + selected cart item IDs; OrderApi fetches authoritative cart, product prices, and coupon server-side
            ShoppingCartDto orderRequest = new()
            {
                CartHeader = new CartHeaderDto
                {
                    Name = cartDto.CartHeader.Name,
                    Email = cartDto.CartHeader.Email,
                    Phone = cartDto.CartHeader.Phone
                },
                SelectedCartDetailsIds = effectiveSelectedIds
            };

            ResponsesDto? response = await _orderService.CreateOrderAsync(orderRequest);
            if (response?.StatusCode == HttpStatusCode.Unauthorized)
            {
                return await RedirectToLoginForExpiredSessionAsync();
            }
            if (response is { IsSuccess: true, Result: not null })
            {
                OrderHeaderDto? orderHeaderDto = JsonConvert.DeserializeObject<OrderHeaderDto>(Convert.ToString(response.Result)!);
                if (orderHeaderDto != null)
                {
                    TempData["Success"] = response.Message;

                    var configuredBaseUrl = _configuration["AppSettings:PublicBaseUrl"];
                    var domain = !string.IsNullOrWhiteSpace(configuredBaseUrl)
                        ? configuredBaseUrl.TrimEnd('/') + "/"
                        : $"{Request.Scheme}://{Request.Host.Value}/";

                    StripeRequestDto stripeRequestDto = new()
                    {
                        ApprovedUrl = domain + "cart/Confirmation?orderId=" + orderHeaderDto.OrderHeaderId,
                        CancelUrl = domain + "Order/OrderDetails/" + orderHeaderDto.OrderHeaderId,
                        OrderHeader = new OrderHeaderDto
                        {
                            OrderHeaderId = orderHeaderDto.OrderHeaderId
                        }
                    };

                    var stripeResponse = await _orderService.CreateStripeSessionAsync(stripeRequestDto);
                    if (stripeResponse?.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        return await RedirectToLoginForExpiredSessionAsync();
                    }
                    if (stripeResponse is { IsSuccess: true, Result: not null })
                    {
                        StripeRequestDto? stripeResult = JsonConvert.DeserializeObject<StripeRequestDto>(Convert.ToString(stripeResponse.Result)!);
                        if (!string.IsNullOrWhiteSpace(stripeResult?.StripeSessionUrl))
                        {
                            return Redirect(stripeResult.StripeSessionUrl);
                        }
                    }

                    TempData["Error"] = (stripeResponse?.Message ?? "Unable to create payment session.")
                        + " Your order is saved under Unpaid so you can retry payment anytime.";
                    return RedirectToAction("OrderDetails", "Order", new { id = orderHeaderDto.OrderHeaderId });
                }
            }

            TempData["Error"] = response?.Message ?? "Failed to create order.";
            return RedirectToAction(nameof(CartCheckOut), new { selectedIds = effectiveSelectedIds });

        }

        [HttpPost]
        public async Task<IActionResult> ApplyCoupon(ShoppingCartDto shoppingCartDto)
        {
            var id = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            ResponsesDto? response = await _cartService.ApplyCouponAsync(shoppingCartDto);

            if (response.IsSuccess == false)
            {
                TempData["Error"] = response.Message;
                return RedirectToAction(nameof(CartIndex));
            }

            if (response != null && response.IsSuccess)
            {
                TempData["Success"] = response.Message;
                return RedirectToAction(nameof(CartIndex));
            }
            TempData["Error"] = response.Message;
            return RedirectToAction(nameof(CartIndex));
        }
        [HttpPost]
        public async Task<IActionResult> RemoveCoupon(ShoppingCartDto shoppingCartDto)
        {
            var id = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            shoppingCartDto.CartHeader.CouponCode = string.Empty;
            ResponsesDto? response = await _cartService.RemoveCouponAsync(shoppingCartDto);

            if (response != null && response.IsSuccess)
            {
                TempData["Success"] = response.Message;
                return RedirectToAction(nameof(CartIndex));
            }
            TempData["Error"] = response.Message;
            return RedirectToAction(nameof(CartIndex));
        }

        [HttpPost]
        public async Task<IActionResult> UpdateQuantity(int cartDetailsId, int count)
        {
            if (cartDetailsId <= 0 || count <= 0)
            {
                TempData["Error"] = "Quantity must be at least 1.";
                return RedirectToAction(nameof(CartIndex));
            }

            ResponsesDto? response = await _cartService.UpdateQuantityAsync(cartDetailsId, count);
            if (response?.StatusCode == HttpStatusCode.Unauthorized)
            {
                return await RedirectToLoginForExpiredSessionAsync();
            }

            if (response is { IsSuccess: true })
            {
                TempData["Success"] = string.IsNullOrWhiteSpace(response.Message) ? "Quantity updated." : response.Message;
            }
            else
            {
                TempData["Error"] = response?.Message ?? "Failed to update quantity.";
            }
            return RedirectToAction(nameof(CartIndex));
        }

        public async Task<IActionResult> Remove(int CartId)
        {
            var id = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value; ;
            ResponsesDto? response = await _cartService.RemoveFromCartAsync(CartId);

            if (response != null && response.IsSuccess)
            {
                TempData["Success"] = response.Message;
                return RedirectToAction(nameof(CartIndex));
            }
            TempData["Error"] = response.Message;
            return RedirectToAction(nameof(CartIndex));
        }

        private sealed record CartLoadResult(ShoppingCartDto Cart, bool IsSuccess, bool IsUnauthorized, string? ErrorMessage);

        private async Task<CartLoadResult> LoadCartForCurrentUserAsync()
        {
            var id = User.FindFirstValue(JwtRegisteredClaimNames.Sub)
                ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(id))
            {
                return new CartLoadResult(new ShoppingCartDto(), false, true, "Session expired.");
            }

            ResponsesDto? response = await _cartService.GetCartByUserIdAsync(id);
            if (response == null)
            {
                return new CartLoadResult(new ShoppingCartDto(), false, false, "Unable to contact shopping cart service.");
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                return new CartLoadResult(new ShoppingCartDto(), false, true, "Your session has expired. Please log in again.");
            }

            if (response is { IsSuccess: true, Result: not null })
            {
                ShoppingCartDto? cart = JsonConvert.DeserializeObject<ShoppingCartDto>(Convert.ToString(response.Result)!);
                if (cart != null)
                {
                    cart.CartHeader ??= new CartHeaderDto { UserId = id };
                    cart.CartDetails ??= new List<CartDetailsDto>();
                    return new CartLoadResult(cart, true, false, null);
                }
                return new CartLoadResult(new ShoppingCartDto(), false, false, "Invalid cart response from server.");
            }

            return new CartLoadResult(
                new ShoppingCartDto(),
                false,
                false,
                string.IsNullOrWhiteSpace(response.Message) ? "Unable to load your shopping cart." : response.Message);
        }

        private async Task<IActionResult> RedirectToLoginForExpiredSessionAsync()
        {
            await HttpContext.SignOutAsync();
            _tokenProvider.ClearToken();
            TempData["Error"] = "Your session has expired. Please log in again.";
            return RedirectToAction("Login", "Auth");
        }


    }
}
