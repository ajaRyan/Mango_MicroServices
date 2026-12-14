using Mango.Service.ShoppingCartApi.Data;
using Mango.Service.ShoppingCartApi.Models;
using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Service.ShoppingCartApi.Models.DTO;
using Mango.Service.ShoppingCartApi.Services.IServices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Mango.Service.ShoppingCartApi.Controllers
{
    [Route("api/CartApi")]
    [ApiController]
    [Authorize]
    public class CartsController : ControllerBase
    {
        private readonly ResponsesDto _response;
        private readonly ApplicationDbContext _db;
        private readonly IProductService _productService;
        private readonly ICouponService _couponService;
        public CartsController(ApplicationDbContext db, IProductService productService, ICouponService couponService)
        {
            _response = new ResponsesDto();
            _db = db;
            _productService = productService;
            _couponService = couponService;
        }

        private string? GetCallerUserId() =>
            User.FindFirstValue(JwtRegisteredClaimNames.Sub)
            ?? User.FindFirstValue(ClaimTypes.NameIdentifier);

        [HttpGet("cart/{userId}")]
        public async Task<ActionResult<ResponsesDto>> GetCart([FromRoute] string userId)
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

                if (!string.IsNullOrWhiteSpace(userId) &&
                    !string.Equals(userId, callerUserId, StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to access this cart.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                // Always query by callerUserId from the authenticated JWT token
                CartHeader? cartHeader = await _db.CartHeaders.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == callerUserId);
                if (cartHeader == null)
                {
                    _response.IsSuccess = true;
                    _response.Message = string.Empty;
                    _response.Result = new ShoppingCartDto
                    {
                        CartHeader = new CartHeaderDto { UserId = callerUserId },
                        CartDetails = new List<CartDetailsDto>()
                    };
                    return Ok(_response);
                }

                ShoppingCartDto cartDto = new()
                {
                    CartHeader = cartHeader.ToDto(),
                    CartDetails = await _db.CartDetails
                        .AsNoTracking()
                        .Where(u => u.CartHeaderId == cartHeader.CartHeaderId)
                        .Select(d => d.ToDto())
                        .ToListAsync()
                };

                IEnumerable<ProductDto>? productList = await _productService.GetProducts();
                if (productList == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Unable to load product details. Please try again later.";
                    _response.Result = null;
                    return Ok(_response);
                }

                var productsById = productList.ToDictionary(p => p.ProductId);
                if (cartDto.CartDetails.Any(item => !productsById.ContainsKey(item.ProductId)))
                {
                    var refreshedProducts = await _productService.GetProducts(forceRefresh: true);
                    if (refreshedProducts != null)
                    {
                        productsById = refreshedProducts.ToDictionary(p => p.ProductId);
                    }
                }
                foreach (var item in cartDto.CartDetails)
                {
                    if (!productsById.TryGetValue(item.ProductId, out var product))
                    {
                        _response.IsSuccess = false;
                        _response.Message = $"Product {item.ProductId} is no longer available. Please remove it from your cart.";
                        _response.Result = null;
                        return Ok(_response);
                    }

                    item.Product = product;
                    cartDto.CartHeader.CartTotal += (item.Count * item.Product.Price);
                }

                if (!string.IsNullOrEmpty(cartDto.CartHeader.CouponCode))
                {
                    CouponDto? coupon = await _couponService.GetCoupon(cartDto.CartHeader.CouponCode);
                    if (coupon != null && !string.IsNullOrEmpty(coupon.CouponCode) && cartDto.CartHeader.CartTotal >= coupon.MinDiscount)
                    {
                        cartDto.CartHeader.Discount = coupon.DiscountAmount;
                        cartDto.CartHeader.CartTotal -= coupon.DiscountAmount;
                    }
                }

                _response.Result = cartDto;
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }


        [HttpPost("CartUpsert")]
        public async Task<ActionResult<ResponsesDto>> CartUpsert([FromBody] ShoppingCartDto cartDto)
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
                    _response.Message = "You are not authorized to modify this cart.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                if (cartDto.CartDetails == null || !cartDto.CartDetails.Any())
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart details cannot be empty.";
                    return Ok(_response);
                }

                cartDto.CartHeader ??= new CartHeaderDto();
                cartDto.CartHeader.UserId = callerUserId;

                var firstDetail = cartDto.CartDetails.First();
                if (firstDetail.Count <= 0)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Quantity must be greater than zero.";
                    return Ok(_response);
                }

                var checkHeader = await _db.CartHeaders.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == callerUserId);
                if (checkHeader == null)
                {
                    // Do not trust CartHeaderId or CouponCode from request body
                    CartHeader newHeader = new()
                    {
                        UserId = callerUserId
                    };
                    _db.CartHeaders.Add(newHeader);
                    await _db.SaveChangesAsync();

                    // Do not trust CartHeaderId or CartDetailsId from request body
                    CartDetails cartDetails = new()
                    {
                        CartHeaderId = newHeader.CartHeaderId,
                        ProductId = firstDetail.ProductId,
                        Count = firstDetail.Count
                    };
                    _db.CartDetails.Add(cartDetails);
                    await _db.SaveChangesAsync();

                    cartDto.CartHeader.CartHeaderId = newHeader.CartHeaderId;
                    firstDetail.CartHeaderId = newHeader.CartHeaderId;
                    firstDetail.CartDetailsId = cartDetails.CartDetailsId;
                }
                else
                {
                    // Lookup by server-side CartHeaderId and ProductId only
                    CartDetails? checkDetail = await _db.CartDetails
                        .FirstOrDefaultAsync(u => u.CartHeaderId == checkHeader.CartHeaderId && u.ProductId == firstDetail.ProductId);
                    if (checkDetail == null)
                    {
                        CartDetails cartDetails = new()
                        {
                            CartHeaderId = checkHeader.CartHeaderId,
                            ProductId = firstDetail.ProductId,
                            Count = firstDetail.Count
                        };
                        _db.CartDetails.Add(cartDetails);
                        await _db.SaveChangesAsync();

                        firstDetail.CartHeaderId = checkHeader.CartHeaderId;
                        firstDetail.CartDetailsId = cartDetails.CartDetailsId;
                    }
                    else
                    {
                        checkDetail.Count += firstDetail.Count;
                        await _db.SaveChangesAsync();

                        firstDetail.Count = checkDetail.Count;
                        firstDetail.CartHeaderId = checkDetail.CartHeaderId;
                        firstDetail.CartDetailsId = checkDetail.CartDetailsId;
                    }
                    cartDto.CartHeader.CartHeaderId = checkHeader.CartHeaderId;
                }
                _response.Result = cartDto;
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }


        [HttpPost("RemoveCart/{cartDetailsId:int}")]
        public async Task<ActionResult<ResponsesDto>> RemoveCartDetails([FromRoute] int cartDetailsId)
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

                CartDetails? cartDetail = await _db.CartDetails
                    .Include(u => u.cartHeader)
                    .FirstOrDefaultAsync(u => u.CartDetailsId == cartDetailsId);
                if (cartDetail == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart item not found.";
                    return Ok(_response);
                }

                if (cartDetail.cartHeader == null ||
                    !string.Equals(cartDetail.cartHeader.UserId, callerUserId, StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to modify this cart.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                int totalCartDetails = await _db.CartDetails.CountAsync(u => u.CartHeaderId == cartDetail.CartHeaderId);
                _db.CartDetails.Remove(cartDetail);

                if (totalCartDetails == 1)
                {
                    _db.CartHeaders.Remove(cartDetail.cartHeader);
                }
                await _db.SaveChangesAsync();
                _response.Message = "Success";
                _response.Result = true;
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }


        [HttpPost("ApplyCoupon")]
        public async Task<ActionResult<ResponsesDto>> ApplyCoupon([FromBody] ShoppingCartDto cartDto)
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
                    _response.Message = "You are not authorized to modify this cart.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                var cartHeaderFromDb = await _db.CartHeaders.FirstOrDefaultAsync(u => u.UserId == callerUserId);
                if (cartHeaderFromDb == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart not found.";
                    return Ok(_response);
                }

                var couponCode = cartDto.CartHeader?.CouponCode ?? string.Empty;
                CouponDto? validateCoupon = string.IsNullOrWhiteSpace(couponCode)
                    ? null
                    : await _couponService.GetCoupon(couponCode);

                if (validateCoupon != null && !string.IsNullOrEmpty(validateCoupon.CouponCode))
                {
                    cartHeaderFromDb.CouponCode = validateCoupon.CouponCode;
                    _db.CartHeaders.Update(cartHeaderFromDb);
                    await _db.SaveChangesAsync();
                    _response.Result = true;
                    _response.Message = "Added Coupon";
                }
                else
                {
                    _response.IsSuccess = false;
                    _response.Message = "Invalid Coupon";
                }
            }
            catch (Exception ex)
            {
                _response.Message = ex.Message.ToString();
                _response.IsSuccess = false;
            }
            return Ok(_response);
        }


        [HttpPost("RemoveCoupon")]
        public async Task<ActionResult<ResponsesDto>> RemoveCoupon([FromBody] ShoppingCartDto cartDto)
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
                    _response.Message = "You are not authorized to modify this cart.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                var cartHeaderFromDb = await _db.CartHeaders.FirstOrDefaultAsync(u => u.UserId == callerUserId);
                if (cartHeaderFromDb == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart not found.";
                    return Ok(_response);
                }
                cartHeaderFromDb.CouponCode = string.Empty;
                _db.CartHeaders.Update(cartHeaderFromDb);
                await _db.SaveChangesAsync();
                _response.Result = true;
                _response.Message = "Removed Coupon";
            }
            catch (Exception ex)
            {
                _response.Message = ex.Message.ToString();
                _response.IsSuccess = false;
            }
            return Ok(_response);
        }

        [HttpPost("UpdateQuantity")]
        public async Task<ActionResult<ResponsesDto>> UpdateQuantity([FromBody] CartDetailsDto detailDto)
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

                if (detailDto == null || detailDto.CartDetailsId <= 0 || detailDto.Count <= 0)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Quantity must be greater than zero.";
                    return Ok(_response);
                }

                CartDetails? cartDetail = await _db.CartDetails
                    .Include(u => u.cartHeader)
                    .FirstOrDefaultAsync(u => u.CartDetailsId == detailDto.CartDetailsId);

                if (cartDetail == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart item not found.";
                    return Ok(_response);
                }

                if (cartDetail.cartHeader == null ||
                    !string.Equals(cartDetail.cartHeader.UserId, callerUserId, StringComparison.Ordinal))
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to modify this cart.";
                    return StatusCode(StatusCodes.Status403Forbidden, _response);
                }

                cartDetail.Count = detailDto.Count;
                await _db.SaveChangesAsync();

                _response.IsSuccess = true;
                _response.Result = cartDetail.ToDto();
                _response.Message = "Quantity updated.";
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }

        [HttpPost("ClearCart")]
        public async Task<ActionResult<ResponsesDto>> ClearCart()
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

                var cartHeader = await _db.CartHeaders.FirstOrDefaultAsync(u => u.UserId == callerUserId);
                if (cartHeader != null)
                {
                    var details = await _db.CartDetails
                        .Where(d => d.CartHeaderId == cartHeader.CartHeaderId)
                        .ToListAsync();
                    if (details.Count > 0)
                    {
                        _db.CartDetails.RemoveRange(details);
                    }
                    _db.CartHeaders.Remove(cartHeader);
                    await _db.SaveChangesAsync();
                }

                _response.IsSuccess = true;
                _response.Result = true;
                _response.Message = "Cart cleared.";
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return Ok(_response);
        }

        [HttpPost("RemoveCartItems")]
        public async Task<ActionResult<ResponsesDto>> RemoveCartItems([FromBody] List<int>? cartDetailsIds)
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

                if (cartDetailsIds == null || cartDetailsIds.Count == 0)
                {
                    _response.IsSuccess = true;
                    _response.Result = true;
                    _response.Message = "No cart items specified.";
                    return Ok(_response);
                }

                var cartHeader = await _db.CartHeaders.FirstOrDefaultAsync(u => u.UserId == callerUserId);
                if (cartHeader != null)
                {
                    var idSet = cartDetailsIds.Distinct().ToHashSet();
                    var detailsToRemove = await _db.CartDetails
                        .Where(d => d.CartHeaderId == cartHeader.CartHeaderId && idSet.Contains(d.CartDetailsId))
                        .ToListAsync();

                    if (detailsToRemove.Count > 0)
                    {
                        _db.CartDetails.RemoveRange(detailsToRemove);
                        await _db.SaveChangesAsync();

                        var remainingCount = await _db.CartDetails
                            .CountAsync(d => d.CartHeaderId == cartHeader.CartHeaderId);
                        if (remainingCount == 0)
                        {
                            _db.CartHeaders.Remove(cartHeader);
                            await _db.SaveChangesAsync();
                        }
                    }
                }

                _response.IsSuccess = true;
                _response.Result = true;
                _response.Message = "Checked-out cart items removed.";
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


//ShoppingCartDto cartDto = new ShoppingCartDto();
//CartHeader? cartHeader = await _db.CartHeaders.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId);
//if (cartHeader != null)
//{
//    cartDto.CartHeader = _mapper.Map<CartHeaderDto>(cartHeader);
//    IEnumerable<CartDetails> cartDetails = _db.CartDetails
//        .AsNoTracking()
//        .Where(u => u.CartHeaderId == cartHeader.CartHeaderId)
//        .Include(u => u.Product);
//    cartDto.CartDetails = _mapper.Map<IEnumerable<CartDetailsDto>>(cartDetails);
//}
//_response.Result = cartDto;
