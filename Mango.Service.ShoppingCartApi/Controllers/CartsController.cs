using AutoMapper;
using Azure;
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
        private readonly IMapper _mapper;
        private readonly ResponsesDto _response;
        private readonly ApplicationDbContext _db;
        private readonly IProductService _productService;
        private readonly ICouponService _couponService;
        public CartsController(IMapper mapper, ApplicationDbContext db, IProductService productService, ICouponService couponService)
        {
            _mapper = mapper;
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
                //Create Object ShoppingCartDto baru
                ShoppingCartDto cartDto = new()
                {
                    CartHeader = _mapper.Map<CartHeaderDto>(cartHeader)
                };
                //Jika cartHeader tidak null maka cari CartDetails berdasarkan CartHeaderId
                if (cartHeader != null)
                {
                    //Gunakan auto mapper untuk mapping IEnumerable<CartDetails> ke IEnumerable<CartDetailsDto>
                    //Object Refrence data nya menggunakan Expression
                    //Expression: cari CartDetails yang CartHeaderId nya sama dengan cartHeader.CartHeaderId
                    cartDto.CartDetails = _mapper.Map<IEnumerable<CartDetailsDto>>(_db.CartDetails.AsNoTracking().Where(u => u.CartHeaderId == cartHeader.CartHeaderId));
                }
                IEnumerable<ProductDto> productList = await _productService.GetProducts();
                if (cartDto.CartDetails != null)
                {
                    //Hitung total harga di CartHeader
                    foreach (var item in cartDto.CartDetails)
                    {
                        item.Product = productList.FirstOrDefault(u => u.ProductId == item.ProductId);
                        //Tambahkan ke CartTotal dengan rumus Count * Price
                        cartDto.CartHeader.CartTotal += (item.Count * item.Product.Price);
                    }
                }


                //Jika Ada coupon code maka hitung diskon
                if (!string.IsNullOrEmpty(cartDto.CartHeader.CouponCode))
                {
                    CouponDto coupon = await _couponService.GetCoupon(cartDto.CartHeader.CouponCode);
                    if (coupon != null && cartDto.CartHeader.CartTotal >= coupon.MinDiscount)
                    {
                        cartDto.CartHeader.Discount = coupon.DiscountAmount;
                        cartDto.CartHeader.CartTotal -= coupon.DiscountAmount;
                    }
                }


                _response.Result = cartDto;
            }
            catch (Exception ex)
            {
                _response.Message = ex.Message.ToString();
            }
            return _response;
        }


        [HttpPost("CartUpsert")]
        public async Task<ResponsesDto> CartUpsert([FromBody] ShoppingCartDto cartDto)
        {
            try
            {
                var checkHeader = await _db.CartHeaders.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == cartDto.CartHeader.UserId);
                if (checkHeader == null)
                {
                    // <--First Time add Product-->

                    //Buat Object header baru dengan Mapping
                    CartHeader newHeader = _mapper.Map<CartHeader>(cartDto.CartHeader);
                    //Tambahkan ke Database Dulu agar bisa dapat Header ID
                    _db.CartHeaders.Add(newHeader);
                    await _db.SaveChangesAsync();

                    //Add Id CartHeaderId secara manual ke model cartDetails
                    //Note: karna CartDetails di cartDto adalah List maka ambil 1 saja => First()
                    cartDto.CartDetails.First().CartHeaderId = newHeader.CartHeaderId;
                    // Buat object baru CartDetail dengan Mapping dan ambil 1 saja => First();
                    CartDetails cartDetails = _mapper.Map<CartDetails>(cartDto.CartDetails.First());
                    _db.CartDetails.Add(cartDetails);
                    await _db.SaveChangesAsync();

                }
                else
                {
                    //Update The CartDetails
                    CartDetails? checkDetail = _db.CartDetails.AsNoTracking().FirstOrDefault(u => u.cartHeader.UserId == cartDto.CartHeader.UserId && u.ProductId == cartDto.CartDetails.First().ProductId);
                    if (checkDetail == null)
                    {
                        //No same Product => Create new Details

                        // Add Id CartHeaderId secara manual ke model cartDetails
                        //Note: karna CartDetails di cartDto adalah List maka ambil 1 saja => First()
                        cartDto.CartDetails.First().CartHeaderId = checkHeader.CartHeaderId;
                        // Buat object baru CartDetail dengan Mapping dan ambil 1 saja => First();
                        CartDetails cartDetails = _mapper.Map<CartDetails>(cartDto.CartDetails.First());
                        _db.CartDetails.Add(cartDetails);
                        await _db.SaveChangesAsync();
                    }
                    else
                    {
                        //Found Same Product => Update Details Count

                        cartDto.CartDetails.First().Count += checkDetail.Count;
                        cartDto.CartDetails.First().CartHeaderId = checkDetail.CartHeaderId;
                        cartDto.CartDetails.First().CartDetailsId = checkDetail.CartDetailsId;
                        _db.CartDetails.Update(_mapper.Map<CartDetails>(cartDto.CartDetails.First()));
                        await _db.SaveChangesAsync();

                    }
                }
                _response.Result = cartDto;
            }
            catch (Exception ex)
            {
                _response.Message = ex.Message.ToString();
            }
            return _response;
        }


        [HttpPost("RemoveCart/{cartDetailsId:int}")]
        public async Task<ResponsesDto> RemoveCartDetails([FromBody] int cartdDetailsId)
        {
            try
            {
                // Cari CartDetails dengan Id yang sama dengan cartdDetailsId
                CartDetails cartDetail = _db.CartDetails.First(u => u.CartDetailsId == cartdDetailsId);
                // Hitung ada berapa CartDetail dengan id cartHeader yang sama dengan cartDetail.CartHeaderId
                int totalCartDetails = _db.CartDetails.Where(u => u.CartHeaderId == cartDetail.CartHeaderId).Count();
                _db.CartDetails.Remove(cartDetail);

                // Jika hanya ada 1 CartDetail, hapus juga CartHeader-nya
                if (totalCartDetails == 1)
                {
                    //Cari CartHeader dengan Id yang sama dengan cartDetail.CartHeaderId
                    CartHeader cartHeader = _db.CartHeaders.First(u => u.CartHeaderId == cartDetail.CartHeaderId);
                    _db.CartHeaders.Remove(cartHeader);
                }
                _db.SaveChanges();
                _response.Message = "Success";

            }
            catch (Exception ex)
            {
                _response.Message = ex.Message.ToString();
            }
            return _response;
        }


        [HttpPost("ApplyCoupon")]
        public async Task<ResponsesDto> ApplyCoupon([FromBody] ShoppingCartDto cartDto)
        {
            try
            {
                var cartHeaderFromDb = await _db.CartHeaders.FirstAsync(u => u.UserId == cartDto.CartHeader.UserId);
                CouponDto validateCoupon = await _couponService.GetCoupon(cartDto.CartHeader.CouponCode);
                if (!string.IsNullOrEmpty(validateCoupon.CouponCode))
                {
                    cartHeaderFromDb.CouponCode = cartDto.CartHeader.CouponCode;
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
                var cartHeaderFromDb = await _db.CartHeaders.FirstAsync(u => u.UserId == cartDto.CartHeader.UserId);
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
