using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.Diagnostics;
using System.Text.Json;

namespace Mango.Web.Controllers
{
    public class HomeController : Controller
    {
        private readonly IProductService _productService;
        public HomeController(IProductService productService)
        {
            _productService = productService;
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

        public IActionResult Privacy()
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
