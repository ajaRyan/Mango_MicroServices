using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Threading.Tasks;

namespace Mango.Web.Controllers
{
    [Authorize]
    public class CartController : Controller
    {
        private readonly IShoppingCartService _cartService;
        private readonly IOrderService _orderService;
        private readonly IConfiguration _configuration;
        public CartController(IShoppingCartService cartService, IOrderService orderService, IConfiguration configuration)
        {
            _cartService = cartService;
            _orderService = orderService;
            _configuration = configuration;
        }
        [HttpGet]
        public async Task<IActionResult> CartIndex()
        {
            if (!User.Identity.IsAuthenticated)
            {
                return RedirectToAction("Login", "Auth");
            }
            return View(await GetCartByUserID());
        }

        public async Task<IActionResult> Confirmation(int orderId)
        {
            var response = await _orderService.ValidateStripeSessionAsync(orderId);
            if (response != null && response.IsSuccess)
            {
                TempData["Success"] = response.Message;
                string? responseToString = Convert.ToString(response.Result);
                OrderHeaderDto? orderHeader = JsonConvert.DeserializeObject<OrderHeaderDto>(responseToString);
                if (orderHeader.Status == SD.Status_Approved)
                {
                    return View(orderId);
                }
            }

            return View(400);
        }
        [HttpGet]
        public async Task<IActionResult> CartCheckOut()
        {
            ShoppingCartDto cart = await GetCartByUserID();
            if (cart.CartDetails == null || !cart.CartDetails.Any())
            {
                TempData["Error"] ??= "Your shopping cart is empty.";
                return RedirectToAction(nameof(CartIndex));
            }
            return View(cart);
        }
        [HttpPost]
        [ActionName("CartCheckOut")]
        public async Task<IActionResult> CartCheckOut(ShoppingCartDto cartDto)
        {
            ShoppingCartDto cart = await GetCartByUserID();
            if (cart.CartDetails == null || !cart.CartDetails.Any())
            {
                TempData["Error"] ??= "Your shopping cart is empty.";
                return RedirectToAction(nameof(CartIndex));
            }
            cart.CartHeader.Name = cartDto.CartHeader.Name;
            cart.CartHeader.Email = cartDto.CartHeader.Email;
            cart.CartHeader.Phone = cartDto.CartHeader.Phone;

            // Send only contact fields; OrderApi fetches authoritative cart, product prices, and coupon server-side
            ShoppingCartDto orderRequest = new()
            {
                CartHeader = new CartHeaderDto
                {
                    Name = cartDto.CartHeader.Name,
                    Email = cartDto.CartHeader.Email,
                    Phone = cartDto.CartHeader.Phone
                }
            };

            ResponsesDto? response = await _orderService.CreateOrderAsync(orderRequest);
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
                        CancelUrl = domain + "cart/CartCheckOut",
                        OrderHeader = new OrderHeaderDto
                        {
                            OrderHeaderId = orderHeaderDto.OrderHeaderId
                        }
                    };

                    var stripeResponse = await _orderService.CreateStripeSessionAsync(stripeRequestDto);
                    if (stripeResponse is { IsSuccess: true, Result: not null })
                    {
                        StripeRequestDto? stripeResult = JsonConvert.DeserializeObject<StripeRequestDto>(Convert.ToString(stripeResponse.Result)!);
                        if (!string.IsNullOrWhiteSpace(stripeResult?.StripeSessionUrl))
                        {
                            return Redirect(stripeResult.StripeSessionUrl);
                        }
                    }

                    TempData["Error"] = stripeResponse?.Message ?? "Unable to create payment session.";
                    return View(cart);
                }
            }

            TempData["Error"] = response?.Message ?? "Failed to create order.";
            return View(cart);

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

        private async Task<ShoppingCartDto> GetCartByUserID()
        {
            var id = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
            if (string.IsNullOrWhiteSpace(id))
            {
                return new ShoppingCartDto();
            }

            ResponsesDto? response = await _cartService.GetCartByUserIdAsync(id);

            if (response is { IsSuccess: true, Result: not null })
            {
                ShoppingCartDto? cart = JsonConvert.DeserializeObject<ShoppingCartDto>(Convert.ToString(response.Result)!);
                if (cart != null)
                {
                    cart.CartHeader ??= new CartHeaderDto { UserId = id };
                    cart.CartDetails ??= new List<CartDetailsDto>();
                    return cart;
                }
            }
            else if (response != null && !string.IsNullOrWhiteSpace(response.Message))
            {
                TempData["Error"] = response.Message;
            }
            return new ShoppingCartDto();
        }


    }
}
