using Mango.Service.CouponAPI.Data;
using Mango.Service.CouponAPI.Models;
using Mango.Service.CouponAPI.Models.DTO;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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
        public CouponController(ApplicationDbContext Db)
        {
            _Db = Db;
            _response = new ResponsesDto();
        }

        /// <summary>
        /// Method to get coupon by id in the API
        /// </summary>
        /// <param name="id"></param>
        /// <returns>the retun should be Coupon or Null if the input/filter result is null/none</returns>
        [HttpGet("{id:int}")]
        public async Task<ResponsesDto> Get(int id, CancellationToken cancellationToken)
        {
            try
            {
                Coupon? coupon = await _Db.Coupons
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.CouponId == id, cancellationToken);
                if (coupon == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Coupon not found.";
                    return _response;
                }
                _response.Result = coupon.ToDto();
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
        public async Task<ResponsesDto> GetAll(CancellationToken cancellationToken)
        {
            try
            {
                var couponList = await _Db.Coupons
                    .AsNoTracking()
                    .ToListAsync(cancellationToken);
                _response.Result = couponList.Select(c => c.ToDto()).ToList();
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;
        }


        [HttpGet("code/{code}")]
        public async Task<ResponsesDto> GetCouponByCode(string code, CancellationToken cancellationToken)
        {
            try
            {
                var normalizedCode = code.Trim().ToLower();
                Coupon? coupon = await _Db.Coupons
                    .AsNoTracking()
                    .FirstOrDefaultAsync(c => c.CouponCode.ToLower() == normalizedCode, cancellationToken);
                if (coupon == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Coupon not found.";
                    return _response;
                }
                _response.Result = coupon.ToDto();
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
        public async Task<ResponsesDto> Post([FromBody] CouponDto couponDto, CancellationToken cancellationToken)
        {
            try
            {
                Coupon newCoupon = couponDto.ToEntity();
                _Db.Coupons.Add(newCoupon);
                await _Db.SaveChangesAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(Stripe.StripeConfiguration.ApiKey) &&
                    Stripe.StripeConfiguration.ApiKey.StartsWith("sk_test_", StringComparison.Ordinal))
                {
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
                    await service.CreateAsync(options, cancellationToken: cancellationToken);
                }

                _response.Result = newCoupon.ToDto();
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
        public async Task<ResponsesDto> Put([FromBody] CouponDto couponDto, CancellationToken cancellationToken)
        {
            try
            {
                Coupon coupon = couponDto.ToEntity();
                _Db.Coupons.Update(coupon);
                await _Db.SaveChangesAsync(cancellationToken);
                _response.Result = coupon.ToDto();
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
        [HttpDelete("{id:int}")]
        [Authorize(Roles = "ADMIN")]
        public async Task<ResponsesDto> Delete(int id, CancellationToken cancellationToken)
        {
            try
            {
                Coupon? coupon = await _Db.Coupons.FirstOrDefaultAsync(u => u.CouponId == id, cancellationToken);
                if (coupon == null)
                {
                    _response.IsSuccess = false;
                    _response.Message = "Coupon not found.";
                    return _response;
                }
                _Db.Coupons.Remove(coupon);
                await _Db.SaveChangesAsync(cancellationToken);

                if (!string.IsNullOrWhiteSpace(Stripe.StripeConfiguration.ApiKey) &&
                    Stripe.StripeConfiguration.ApiKey.StartsWith("sk_test_", StringComparison.Ordinal))
                {
                    var service = new Stripe.CouponService();
                    await service.DeleteAsync(coupon.CouponCode, cancellationToken: cancellationToken);
                }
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
