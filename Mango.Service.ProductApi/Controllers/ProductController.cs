using AutoMapper;
using Mango.Service.CouponAPI.Models.DTO;
using Mango.Service.ProductApi.Data;
using Mango.Service.ProductApi.Models;
using Mango.Service.ProductApi.Models.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mango.Service.ProductApi.Controllers
{
    [ApiController]
    [Route("api/productApi")]
    public class ProductController : Controller
    {
        private readonly IMapper _Mapper;
        private readonly ApplicationDbContext _Db;
        private readonly ResponsesDto _Response;
        public ProductController(IMapper mapper, ApplicationDbContext db)
        {
            _Mapper = mapper;
            _Response = new ResponsesDto();
            _Db = db;
        }
        [HttpGet]
        public ResponsesDto GetAllProducts()
        {
            try
            {
                IEnumerable<Product> productList = _Db.Products.ToList();
                _Response.Result = _Mapper.Map<IEnumerable<ProductDto>>(productList);
                return _Response;
            }
            catch (Exception ex)
            {
                _Response.IsSuccess = false;
                _Response.Message = ex.Message;
                return _Response;
            }
        }

        [HttpGet("{id:int}")]
        [Authorize]
        public ResponsesDto GetProductById(int id)
        {
            try
            {
                Product product = _Db.Products.First(p => p.ProductId == id);
                _Response.Result = _Mapper.Map<ProductDto>(product);
                return _Response;
            }
            catch (Exception ex)
            {
                _Response.IsSuccess = false;
                _Response.Message = ex.Message;
                return _Response;
            }
        }


        [HttpPut]
        [Authorize(Roles = "ADMIN")]
        public ResponsesDto UpdateProduct(ProductDto productDto)
        {
            try
            {
                Product product = _Mapper.Map<Product>(productDto);
                if (productDto.Image != null)
                {
                    try
                    {
                        if (!string.IsNullOrEmpty(product.ImageLocalPath))
                        {
                            var OldPath = Path.Combine(Directory.GetCurrentDirectory(), product.ImageLocalPath);
                            if (System.IO.File.Exists(OldPath))
                            {
                                System.IO.File.Delete(OldPath);
                            }
                        }

                        var fileName = product.ProductId.ToString() + Path.GetExtension(productDto.Image.FileName);
                        string filePath = @"wwwroot\ProductImages\" + fileName;
                        var fileDirectory = Path.Combine(Directory.GetCurrentDirectory(), filePath);



                        using (var stream = new FileStream(fileDirectory, FileMode.Create))
                        {
                            productDto.Image.CopyTo(stream);
                        }

                        var baseUrl = $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}{HttpContext.Request.PathBase}";
                        product.ImageUrl = baseUrl + "/ProductImages/" + fileName;
                        product.ImageLocalPath = filePath;
                    }
                    catch (IOException ex)
                    {
                        _Response.IsSuccess = false;
                        _Response.Message = "Product updated but failed to update image file: " + ex.Message;
                        return _Response;
                    }


                }
                _Db.Products.Update(product);
                _Db.SaveChanges();
                _Response.Result = _Mapper.Map<ProductDto>(product);
                return _Response;

            }
            catch (Exception ex)
            {
                _Response.IsSuccess = false;
                _Response.Message = ex.Message;
                return _Response;
            }
        }


        [HttpPost]
        [Authorize(Roles = "ADMIN")]
        public ResponsesDto CreateProduct(ProductDto productDto)
        {
            try
            {
                Product newProduct = _Mapper.Map<Product>(productDto);
                _Db.Products.Add(newProduct);
                _Db.SaveChanges();
                _Response.Result = _Mapper.Map<ProductDto>(newProduct);

                if (productDto.Image != null)
                {
                    var fileName = newProduct.ProductId.ToString() + Path.GetExtension(productDto.Image.FileName);
                    string filePath = @"wwwroot\ProductImages\" + fileName;
                    var fileDirectory = Path.Combine(Directory.GetCurrentDirectory(), filePath);

                    using (var stream = new FileStream(fileDirectory, FileMode.Create))
                    {
                        productDto.Image.CopyTo(stream);
                    }

                    var baseUrl = $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}{HttpContext.Request.PathBase}";
                    newProduct.ImageUrl = baseUrl + "/ProductImages/" + fileName;
                    newProduct.ImageLocalPath = filePath;
                }
                else
                {
                    newProduct.ImageUrl = "https://placehold.co/603x403";
                }
                _Db.Products.Update(newProduct);
                _Db.SaveChanges();
            }
            catch (Exception ex)
            {
                _Response.IsSuccess = false;
                _Response.Message = ex.Message;
            }
            return _Response;
        }


        [HttpDelete("{id:int}")]
        [Authorize(Roles = "ADMIN")]
        public ResponsesDto DeleteProduct(int id)
        {
            try
            {
                Product product = _Db.Products.First(p => p.ProductId == id);
                try
                {
                    if (!string.IsNullOrEmpty(product.ImageLocalPath))
                    {
                        var filePath = Path.Combine(Directory.GetCurrentDirectory(), product.ImageLocalPath);
                        if (System.IO.File.Exists(filePath))
                        {
                            System.IO.File.Delete(filePath);
                        }
                    }
                }
                catch (IOException ex)
                {
                    _Response.IsSuccess = false;
                    _Response.Message = "Product deleted but failed to delete image file: " + ex.Message;
                    return _Response;
                }

                _Db.Products.Remove(product);
                _Db.SaveChanges();
                return _Response;
            }
            catch (Exception ex)
            {
                _Response.IsSuccess = false;
                _Response.Message = ex.Message;
                return _Response;
            }
        }
    }
}
