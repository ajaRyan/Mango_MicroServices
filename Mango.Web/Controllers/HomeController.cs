using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.Diagnostics;
using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;

namespace Mango.Web.Controllers
{
    public class HomeController : Controller
    {
        private readonly IProductService _productService;
        private readonly IShoppingCartService _cartService;
        public HomeController(IProductService productService, IShoppingCartService cartService)
        {
            _productService = productService;
            _cartService = cartService;
        }
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            List<ProductDto>? list = new();
            ResponsesDto? response = await _productService.GetAllProductsAsync();
            if (response != null && response.IsSuccess)
            {
                var result = Convert.ToString(response.Result);
                list = JsonConvert.DeserializeObject<List<ProductDto>>(result);
                return View(list);
            }
            else
            {
                TempData["error"] = response?.Message;
            }
            return View(list);

        }
        [HttpGet]
        public async Task<IActionResult> ProductDetail(int productId)
        {
            ProductDto? model = new();
            ResponsesDto response = await  _productService.GetProductByIdAsync(productId);
            if(response != null && response.IsSuccess)
            {
                var result = Convert.ToString(response.Result);
                model = JsonConvert.DeserializeObject<ProductDto>(result);
                return View(model);
            }
            TempData["Error"] = response.Message;
            return RedirectToAction(nameof(Index));
        }
        [HttpPost]
        [ActionName("ProductDetail")]
        [Authorize]
        public async Task<IActionResult> ProductDetail(ProductDto productDto)
        {
            ShoppingCartDto cartDto = new()
            {
                CartHeader = new CartHeaderDto
                {
                    UserId = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value,
                }
            };
            CartDetailsDto cartDetailsDto = new()
            {
                Count = productDto.Count,
                ProductId = productDto.ProductId,
            };
            List<CartDetailsDto> cartDetailsDtos = new()
            {
                cartDetailsDto
            };
            cartDto.CartDetails = cartDetailsDtos;

            ResponsesDto? response = await _cartService.UpSertAsync(cartDto);
            if (response != null && response.IsSuccess)
            {
                TempData["Success"] = "Product added to cart successfully";
                return RedirectToAction(nameof(Index));
            }
            else
            {
                TempData["Error"] = response?.Message;
            }
            return View(productDto);
        }

        public IActionResult Privacy()
        {
            return View();
        }

        [HttpGet]
        public IActionResult AboutCreator()
        {
            return View();
        }

        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
        }
    }
}
