using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Threading.Tasks;

namespace Mango.Web.Controllers
{
    public class CartController : Controller
    {
        private readonly IShoppingCartService _cartService;
        public CartController(IShoppingCartService cartService)
        {
            _cartService = cartService;
        }
        [HttpGet]
        public async Task<IActionResult> CartIndex()
        {
            return View(await GetCartByUserID());
        }
        [HttpGet]
        private async Task<ShoppingCartDto> GetCartByUserID()
        {
            var id = User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value; ;
            ResponsesDto response = await _cartService.GetCartByUserIdAsync(id);

            if(response != null && response.IsSuccess)
            {
                ShoppingCartDto cart = JsonConvert.DeserializeObject<ShoppingCartDto>(Convert.ToString(response.Result));
                return cart;
            }
            return new ShoppingCartDto();
        }
    }
}
