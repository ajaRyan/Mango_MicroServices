using Mango.Service.CouponAPI.Models.DTO;
using Mango.Service.ProductApi.Data;
using Mango.Service.ProductApi.Models;
using Mango.Service.ProductApi.Models.DTO;
using Mango.Service.ProductApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Mango.Service.ProductApi.Controllers
{
    [ApiController]
    [Route("api/productApi")]
    public class ProductController : Controller
    {
        private const string AllProductsCacheKey = "products:all";
        private static string ProductByIdCacheKey(int id) => $"products:id:{id}";
        private static readonly TimeSpan ProductCacheDuration = TimeSpan.FromSeconds(60);

        private readonly ApplicationDbContext _Db;
        private readonly IProductImageService _imageService;
        private readonly IMemoryCache _cache;
        private readonly ResponsesDto _Response;
        public ProductController(ApplicationDbContext db, IProductImageService imageService, IMemoryCache cache)
        {
            _Response = new ResponsesDto();
            _Db = db;
            _imageService = imageService;
            _cache = cache;
        }
        [HttpGet]
        public async Task<ResponsesDto> GetAllProducts(CancellationToken cancellationToken)
        {
            try
            {
                if (!_cache.TryGetValue(AllProductsCacheKey, out List<ProductDto>? cachedList) || cachedList == null)
                {
                    var productList = await _Db.Products
                        .AsNoTracking()
                        .ToListAsync(cancellationToken);
                    cachedList = productList.Select(p => p.ToDto()).ToList();
                    _cache.Set(AllProductsCacheKey, cachedList, ProductCacheDuration);
                }

                _Response.Result = cachedList;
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
        public async Task<ResponsesDto> GetProductById(int id, CancellationToken cancellationToken)
        {
            try
            {
                var cacheKey = ProductByIdCacheKey(id);
                if (!_cache.TryGetValue(cacheKey, out ProductDto? productDto))
                {
                    if (_cache.TryGetValue(AllProductsCacheKey, out List<ProductDto>? cachedAll) && cachedAll != null)
                    {
                        productDto = cachedAll.FirstOrDefault(p => p.ProductId == id);
                    }
                    else
                    {
                        Product? product = await _Db.Products
                            .AsNoTracking()
                            .FirstOrDefaultAsync(p => p.ProductId == id, cancellationToken);
                        productDto = product?.ToDto();
                    }

                    if (productDto != null)
                    {
                        _cache.Set(cacheKey, productDto, ProductCacheDuration);
                    }
                }

                if (productDto == null)
                {
                    _Response.IsSuccess = false;
                    _Response.Message = "Product not found.";
                    return _Response;
                }
                _Response.Result = productDto;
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
                _cache.Remove(AllProductsCacheKey);
                _cache.Remove(ProductByIdCacheKey(product.ProductId));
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

                if (productDto.Image != null)
                {
                    // Upload to Cloudinary BEFORE saving to DB so failed uploads never leave orphan rows without images
                    var uploaded = await _imageService.UploadAsync(productDto.Image, 0, cancellationToken);
                    newProduct.ImageUrl = uploaded.SecureUrl;
                    newProduct.ImageLocalPath = uploaded.PublicId;
                }
                else
                {
                    newProduct.ImageUrl = "https://placehold.co/603x403";
                }

                _Db.Products.Add(newProduct);
                await _Db.SaveChangesAsync(cancellationToken);
                _cache.Remove(AllProductsCacheKey);
                _cache.Remove(ProductByIdCacheKey(newProduct.ProductId));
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
                Product? product = await _Db.Products.FirstOrDefaultAsync(p => p.ProductId == id, cancellationToken);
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
                _cache.Remove(AllProductsCacheKey);
                _cache.Remove(ProductByIdCacheKey(id));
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
