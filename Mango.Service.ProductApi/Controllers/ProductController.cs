using Mango.Service.CouponAPI.Models.DTO;
using Mango.Service.ProductApi.Data;
using Mango.Service.ProductApi.Models;
using Mango.Service.ProductApi.Models.DTO;
using Mango.Service.ProductApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Mango.Service.ProductApi.Controllers
{
    [ApiController]
    [Route("api/productApi")]
    public class ProductController : Controller
    {
        private readonly ApplicationDbContext _Db;
        private readonly IProductImageService _imageService;
        private readonly ResponsesDto _Response;
        public ProductController(ApplicationDbContext db, IProductImageService imageService)
        {
            _Response = new ResponsesDto();
            _Db = db;
            _imageService = imageService;
        }
        [HttpGet]
        public ResponsesDto GetAllProducts()
        {
            try
            {
                IEnumerable<Product> productList = _Db.Products.ToList();
                _Response.Result = productList.Select(p => p.ToDto()).ToList();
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
        public ResponsesDto GetProductById(int id)
        {
            try
            {
                Product? product = _Db.Products.FirstOrDefault(p => p.ProductId == id);
                if (product == null)
                {
                    _Response.IsSuccess = false;
                    _Response.Message = "Product not found.";
                    return _Response;
                }
                _Response.Result = product.ToDto();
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
        public async Task<ResponsesDto> UpdateProduct(ProductDto productDto, CancellationToken cancellationToken)
        {
            try
            {
                Product product = productDto.ToEntity();
                if (productDto.Image != null)
                {
                    try
                    {
                        var previousPublicId = product.ImageLocalPath;
                        var uploaded = await _imageService.UploadAsync(productDto.Image, product.ProductId, cancellationToken);
                        product.ImageUrl = uploaded.SecureUrl;
                        product.ImageLocalPath = uploaded.PublicId;

                        if (!string.IsNullOrWhiteSpace(previousPublicId))
                        {
                            await _imageService.DeleteAsync(previousPublicId, cancellationToken);
                        }
                    }
                    catch (Exception ex)
                    {
                        _Response.IsSuccess = false;
                        _Response.Message = "Product updated failed while uploading image to Cloudinary: " + ex.Message;
                        return _Response;
                    }
                }
                _Db.Products.Update(product);
                await _Db.SaveChangesAsync(cancellationToken);
                _Response.Result = product.ToDto();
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
        public async Task<ResponsesDto> CreateProduct(ProductDto productDto, CancellationToken cancellationToken)
        {
            try
            {
                Product newProduct = productDto.ToEntity();
                _Db.Products.Add(newProduct);
                await _Db.SaveChangesAsync(cancellationToken);

                if (productDto.Image != null)
                {
                    var uploaded = await _imageService.UploadAsync(productDto.Image, newProduct.ProductId, cancellationToken);
                    newProduct.ImageUrl = uploaded.SecureUrl;
                    newProduct.ImageLocalPath = uploaded.PublicId;
                }
                else
                {
                    newProduct.ImageUrl = "https://placehold.co/603x403";
                }
                _Db.Products.Update(newProduct);
                await _Db.SaveChangesAsync(cancellationToken);
                _Response.Result = newProduct.ToDto();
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
        public async Task<ResponsesDto> DeleteProduct(int id, CancellationToken cancellationToken)
        {
            try
            {
                Product? product = _Db.Products.FirstOrDefault(p => p.ProductId == id);
                if (product == null)
                {
                    _Response.IsSuccess = false;
                    _Response.Message = "Product not found.";
                    return _Response;
                }

                if (!string.IsNullOrWhiteSpace(product.ImageLocalPath))
                {
                    await _imageService.DeleteAsync(product.ImageLocalPath, cancellationToken);
                }

                _Db.Products.Remove(product);
                await _Db.SaveChangesAsync(cancellationToken);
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
