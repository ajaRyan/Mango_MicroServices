using Mango.Service.ShoppingCartApi.Data;
using Mango.Service.ShoppingCartApi.Models;
using Mango.Service.ShoppingCartApi.Models.Dto;
using Mango.Service.ShoppingCartApi.Models.DTO;
using Mango.Service.ShoppingCartApi.Services.IServices;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Reflection.PortableExecutable;

namespace Mango.Service.ShoppingCartApi.Controllers
{
    [Route("api/CartApi")]
    [ApiController]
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

        [HttpGet("cart/{userId}")]
        public async Task<ResponsesDto> GetCart([FromRoute] string userId)
        {
            try
            {
                //Cari CartHeader berdasarkan userId
                CartHeader? cartHeader = await _db.CartHeaders.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId);
                if (cartHeader == null)
                {
                    _response.Message = StatusCodes.Status204NoContent.ToString();
                    _response.IsSuccess = false;
                    _response.Result = null;
                    return _response;
                }
                ShoppingCartDto cartDto = new()
                {
                    CartHeader = cartHeader.ToDto()
                };
                if (cartHeader != null)
                {
                    cartDto.CartDetails = _db.CartDetails
                        .AsNoTracking()
                        .Where(u => u.CartHeaderId == cartHeader.CartHeaderId)
                        .Select(d => d.ToDto())
                        .ToList();
                }
                IEnumerable<ProductDto> productList = await _productService.GetProducts();
                if (cartDto.CartDetails != null)
                {
                    //Hitung total harga di CartHeader
                    foreach (var item in cartDto.CartDetails)
                    {
                        item.Product = productList.FirstOrDefault(u => u.ProductId == item.ProductId);
                        if (item.Product != null)
                        {
                            //Tambahkan ke CartTotal dengan rumus Count * Price
                            cartDto.CartHeader.CartTotal += (item.Count * item.Product.Price);
                        }
                    }
                }


                //Jika Ada coupon code maka hitung diskon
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
            return _response;
        }


        [HttpPost("CartUpsert")]
        public async Task<ResponsesDto> CartUpsert([FromBody] ShoppingCartDto cartDto)
        {
            try
            {
                if (cartDto.CartDetails == null || !cartDto.CartDetails.Any())
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart details cannot be empty.";
                    return _response;
                }

                var firstDetail = cartDto.CartDetails.First();
                var checkHeader = await _db.CartHeaders.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == cartDto.CartHeader.UserId);
                if (checkHeader == null)
                {
                    // <--First Time add Product-->

                    //Buat Object header baru dengan Mapping
                    CartHeader newHeader = cartDto.CartHeader.ToEntity();
                    //Tambahkan ke Database Dulu agar bisa dapat Header ID
                    _db.CartHeaders.Add(newHeader);
                    await _db.SaveChangesAsync();

                    firstDetail.CartHeaderId = newHeader.CartHeaderId;
                    CartDetails cartDetails = firstDetail.ToEntity();
                    _db.CartDetails.Add(cartDetails);
                    await _db.SaveChangesAsync();
                }
                else
                {
                    //Update The CartDetails
                    CartDetails? checkDetail = await _db.CartDetails.AsNoTracking()
                        .FirstOrDefaultAsync(u => u.CartHeaderId == checkHeader.CartHeaderId && u.ProductId == firstDetail.ProductId);
                    if (checkDetail == null)
                    {
                        //No same Product => Create new Details
                        firstDetail.CartHeaderId = checkHeader.CartHeaderId;
                        CartDetails cartDetails = firstDetail.ToEntity();
                        _db.CartDetails.Add(cartDetails);
                        await _db.SaveChangesAsync();
                    }
                    else
                    {
                        firstDetail.Count += checkDetail.Count;
                        firstDetail.CartHeaderId = checkDetail.CartHeaderId;
                        firstDetail.CartDetailsId = checkDetail.CartDetailsId;
                        _db.CartDetails.Update(firstDetail.ToEntity());
                        await _db.SaveChangesAsync();
                    }
                }
                _response.Result = cartDto;
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }


        [HttpPost("RemoveCart/{cartDetailsId:int}")]
        public async Task<ResponsesDto> RemoveCartDetails([FromRoute] int cartDetailsId)
        {
            try
            {
                CartDetails? cartDetail = await _db.CartDetails.FirstOrDefaultAsync(u => u.CartDetailsId == cartDetailsId);
                if (cartDetail == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart item not found.";
                    return _response;
                }

                int totalCartDetails = await _db.CartDetails.CountAsync(u => u.CartHeaderId == cartDetail.CartHeaderId);
                _db.CartDetails.Remove(cartDetail);

                if (totalCartDetails == 1)
                {
                    CartHeader? cartHeader = await _db.CartHeaders.FirstOrDefaultAsync(u => u.CartHeaderId == cartDetail.CartHeaderId);
                    if (cartHeader != null)
                    {
                        _db.CartHeaders.Remove(cartHeader);
                    }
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
            return _response;
        }


        [HttpPost("ApplyCoupon")]
        public async Task<ResponsesDto> ApplyCoupon([FromBody] ShoppingCartDto cartDto)
        {
            try
            {
                var cartHeaderFromDb = await _db.CartHeaders.FirstOrDefaultAsync(u => u.UserId == cartDto.CartHeader.UserId);
                if (cartHeaderFromDb == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart not found.";
                    return _response;
                }

                var couponCode = cartDto.CartHeader.CouponCode ?? string.Empty;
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
            return _response;
        }


        [HttpPost("RemoveCoupon")]
        public async Task<ResponsesDto> RemoveCoupon([FromBody] ShoppingCartDto cartDto)
        {
            try
            {
                var cartHeaderFromDb = await _db.CartHeaders.FirstOrDefaultAsync(u => u.UserId == cartDto.CartHeader.UserId);
                if (cartHeaderFromDb == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Cart not found.";
                    return _response;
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
            return _response;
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
