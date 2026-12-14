
using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;

namespace Mango.Web.Controllers
{
    [Authorize(Roles = SD.RoleAdmin)]
    public class ProductController : Controller
    {
        private readonly IProductService _productService;
        public ProductController(IProductService productService)
        {
            _productService = productService;
        }

        [HttpGet]
        public async Task<IActionResult> ProductIndex()
        {
            List<ProductDto> products = new List<ProductDto>();
            ResponsesDto? response = await _productService.GetAllProductsAsync();
            if (response != null && response.IsSuccess)
            {
                var Result = Convert.ToString(response.Result);
                products = JsonConvert.DeserializeObject<List<ProductDto>>(Result ?? string.Empty) ?? new List<ProductDto>();
            }
            else
            {
                var errorMessage = string.IsNullOrWhiteSpace(response?.Message)
                    ? "Unable to load products right now. Please try again."
                    : response.Message;
                TempData["Error"] = errorMessage;
                ViewBag.LoadError = errorMessage;
            }
            return View(products);
        }

        [HttpGet]
        public IActionResult ProductCreate()
        {
            return View();
        }
        [HttpPost]
        public async Task<IActionResult> ProductCreate(ProductDto model)
        {
            if (ModelState.IsValid)
            {
                ResponsesDto? response = await _productService.CreateProductsAsync(model);
                if (response != null && response.IsSuccess)
                {
                    TempData["Success"] = "Created Product";
                    return RedirectToAction(nameof(ProductIndex));
                }
                else
                {
                    TempData["Error"] = response?.Message;
                }
            }
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> ProductDelete(int ProductId)
        {
            ResponsesDto? response = await _productService.GetProductByIdAsync(ProductId);
            if (response != null && response.IsSuccess)
            {
                var Result = Convert.ToString(response.Result);
                var product = Newtonsoft.Json.JsonConvert.DeserializeObject<ProductDto>(Result);
                return View(product);
            }
            else
            {
                TempData["Error"] = response?.Message;
            }
            return RedirectToAction(nameof(ProductIndex));
        }
        [HttpPost]
        public async Task<IActionResult> ProductDelete(ProductDto model)
        {
            ResponsesDto? response = await _productService.DeleteProductsAsync(model.ProductId);
            if (response != null && response.IsSuccess)
            {
                TempData["Success"] = "Berhasil Di Hapus";
                return RedirectToAction(nameof(ProductIndex));
            }
            else
            {
                TempData["Error"] = response?.Message;
            }
            return View(model);
        }
        [HttpGet]
        public async Task<IActionResult> ProductEdit(int ProductId)
        {
            if (ModelState.IsValid)
            {
                ResponsesDto? response = await _productService.GetProductByIdAsync(ProductId);
                if (response != null && response.IsSuccess)
                {
                    var Result = Convert.ToString(response.Result);
                    var product = Newtonsoft.Json.JsonConvert.DeserializeObject<ProductDto>(Result);
                    return View(product);
                }
                else
                {
                    TempData["Error"] = response?.Message;
                }
            }
            else
            {
                TempData["Error"] = "Model State Invalid";
                return View();
            }

            return RedirectToAction(nameof(ProductIndex));
        }
        [HttpPost]
        public async Task<IActionResult> ProductEdit(ProductDto model)
        {
            if (ModelState.IsValid)
            {
                ResponsesDto? response = await _productService.UpdateProductsAsync(model);
                if (response != null && response.IsSuccess)
                {
                    TempData["Success"] = "Berhasil Di Update";
                    return RedirectToAction(nameof(ProductIndex));
                }
                else
                {
                    TempData["Error"] = response?.Message;
                }
            }
            return View(model);

        }
    }
}
