using AutoMapper;
using Mango.Service.CouponAPI.Data;
using Mango.Service.CouponAPI.Models;
using Mango.Service.CouponAPI.Models.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Mango.Service.CouponAPI.Controllers
{
    [Route("api/couponApi")]
    [ApiController]
    //Menggunakan Authorize untuk mengamankan endpoint API dan di set di Program.cs pada bagian Authentication dan Authorization[Pakai JWT Bearer]
    [Authorize]
    public class CouponController : ControllerBase
    {
        private readonly ApplicationDbContext _Db;
        private readonly ResponsesDto _response;
        private readonly IMapper _mapper;
        public CouponController(ApplicationDbContext Db, IMapper mapper)
        {
            _Db = Db;
            _response = new ResponsesDto();
            _mapper = mapper;
        }

        /// <summary>
        /// Method to get coupon by id in the API
        /// </summary>
        /// <param name="id"></param>
        /// <returns>the retun should be Coupon or Null if the input/filter result is null/none</returns>
        [HttpGet("GetById/{id:int}")]
        public ResponsesDto Get(int id)
        {
            try
            {
                Coupon coupon = _Db.Coupons.First(c => c.CouponId == id);
                //Simpan ke dalam _Response.Result Return object CouponDto dan source data object dari {coupon}
                _response.Result = _mapper.Map<CouponDto>(coupon);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }
        /// <summary>
        /// The get all coupons method in the API
        /// </summary>
        /// <returns>it Shoulde reeturn All the data Coupon table in the database</returns>
        [HttpGet]
        public ResponsesDto GetAll()
        {
            try
            {
                IEnumerable<Coupon> CouponList = _Db.Coupons.ToList();
                //Simpan ke dalam _Response.Result Return object IEnumerable<CouponDto> dan source data object dari {CouponList}
                _response.Result = _mapper.Map<IEnumerable<CouponDto>>(CouponList);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }

        [HttpGet("GetCouponByCode/{code}")]
        public ResponsesDto GetCouponByCode(string code)
        {
            try
            {
                Coupon coupon = _Db.Coupons.First(c => c.CouponCode.ToLower() == code.ToLower());
                //Simpan ke dalam _Response.Result Return object CouponDto dan source data object dari {coupon}
                _response.Result = _mapper.Map<CouponDto>(coupon);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }

        [HttpPost]
        [Authorize(Roles = "ADMIN")]
        public ResponsesDto Post([FromBody] CouponDto couponDto)
        {
            try
            {
                //Buat object Coupon baru dengan type Coupon dan source data dari {couponDto}
                Coupon newCoupon = _mapper.Map<Coupon>(couponDto);
                _Db.Coupons.Add(newCoupon);
                _Db.SaveChanges();


                var options = new Stripe.CouponCreateOptions
                {
                    DurationInMonths = 3,
                    Duration = "repeating",
                    AmountOff = (long)(couponDto.DiscountAmount * 100),
                    Name = couponDto.CouponCode,
                    Currency = "usd",
                    Id = couponDto.CouponCode,
                };
                var service = new Stripe.CouponService();
                service.Create(options);

                //Simpan ke dalam _Response.Result Return object CouponDto dan source data object dari {newCoupon}
                _response.Result = _mapper.Map<CouponDto>(newCoupon);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }
        [HttpPut]
        [Authorize(Roles = "ADMIN")]
        public ResponsesDto Put([FromBody] CouponDto couponDto)
        {
            try
            {
                //Buat object Coupon baru dengan type Coupon dan source data dari {couponDto}
                Coupon coupon = _mapper.Map<Coupon>(couponDto);
                _Db.Coupons.Update(coupon);
                _Db.SaveChanges();
                //Simpan ke dalam _Response.Result Return object CouponDto dan source data object dari {coupon}
                _response.Result = _mapper.Map<CouponDto>(coupon);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }
        //[HttpDelete("Delete/{id:int}")]
        //[Route("{id:int}")]
        [HttpDelete]
        [Route("{id:int}")]
        [Authorize(Roles = "ADMIN")]
        public ResponsesDto Delete(int id)
        {
            try
            {
                Coupon coupon = _Db.Coupons.First(u => u.CouponId == id);
                _Db.Coupons.Remove(coupon);
                _Db.SaveChanges();

                
                var service = new Stripe.CouponService();
                service.Delete(coupon.CouponCode);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }
    }

    #region WorkFlow Diagram
    /*
     * Workflow Diagram untuk CouponController
     * 
     * +---------------------+
     * |  Start              |
     * +---------------------+
     *            |
     *            v
     * +---------------------+
     * |  Receive HTTP       |<-----------------------------+
     * |  Request            |                              |
     * +---------------------+                              |
     *            |                                         |
     *            v                                         |
     * +---------------------+                              |
     * |  Authenticate User  |                              |
     * +---------------------+                              |
     *            |                                         |
     *            v                                         |
     * +---------------------+                              |
     * |  Authorize User     |                              |
     * +---------------------+                              |
     *            |                                         |
     *            v                                         |
     * +---------------------+                              |
     * |  Process Request    |                              |
     * |  (CRUD Operations)  |                              |
     * +---------------------+                              |
     *            |                                         |
     *            v                                         |
     * +---------------------+                              |
     * |  Handle Exceptions  |------------------------------+
     * +---------------------+
     *            |
     *            v
     * +---------------------+
     * |  Send HTTP Response |
     * +---------------------+
     *            |
     *            v
     * +---------------------+
     * |        End          |
     * +---------------------+
     */

    #endregion


}
