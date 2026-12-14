using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Mango.Web.Controllers
{
    [Authorize(Roles = SD.RoleAdmin)]
    public class CouponController : Controller
    {
        private readonly ICouponService _couponServices;
        public CouponController(ICouponService couponServices)
        {
            _couponServices = couponServices;
        }
        /// <summary>
        /// Action GetAll untuk Coupons
        /// </summary>
        /// <returns>Mengembalikan List Of Coupons Jika ada dan Jika method Success</returns>
        [HttpGet]
        public async Task<IActionResult> CouponIndex()
        {
            List<CouponDto> coupons = new List<CouponDto>();
            ResponsesDto? response = await _couponServices.GetAllCouponsAsync();
            if (response != null && response.IsSuccess)
            {
                var Result = Convert.ToString(response.Result);
                coupons = JsonConvert.DeserializeObject<List<CouponDto>>(Result ?? string.Empty) ?? new List<CouponDto>();
            }
            else
            {
                var errorMessage = string.IsNullOrWhiteSpace(response?.Message)
                    ? "Unable to load coupons right now. Please try again."
                    : response.Message;
                TempData["Error"] = errorMessage;
                ViewBag.LoadError = errorMessage;
            }
            return View(coupons);
        }
        [HttpGet]
        public IActionResult CouponCreate()
        {
            return View();
        }
        [HttpPost]
        public async Task<IActionResult> CouponCreate(CouponDto model)
        {
            if (ModelState.IsValid)
            {
                ResponsesDto? responses = await _couponServices.CreateCouponsAsync(model);
                if (responses != null && responses.IsSuccess)
                {
                    TempData["Success"] = "Berhasil Di buat";
                    return RedirectToAction(nameof(CouponIndex));                    
                }
                else
                {
                    TempData["Error"] = responses?.Message;
                }
            }

            return View(model);
        }
        [HttpGet]
        public async Task<IActionResult> CouponDelete(int CouponId)
        {
            ResponsesDto? response = await _couponServices.GetCouponByIdAsync(CouponId);
            if(response != null && response.IsSuccess)
            {

                //Ubah ke Sring agar bisa dibaca oleh JsonConvert
                var Result = Convert.ToString(response.Result);
                //DeserializeObject untuk ubah string Json ke List Of CouponDto
                CouponDto? coupon = JsonConvert.DeserializeObject<CouponDto>(Result);
                return View(coupon);
            }
            return NotFound();
        }
        [HttpPost]
        public async Task<IActionResult> CouponDelete(CouponDto model)
        {
            ResponsesDto? Response = await _couponServices.DeleteCouponsAsync(model.CouponId);
            if(Response != null && Response.IsSuccess)
            {
                TempData["Success"] = "Berhasil Di Hapus";
                return RedirectToAction(nameof(CouponIndex));
            }
            else
            {
                TempData["Error"] = Response?.Message;
            }
            return View();
        }

        #region Controller Workflow Summary
        /*
         * Membuat Variable Response Dto untuk menampung Return Data pada {Mehthod} di CouponServices
         * jika Response tidak null dan IsSuccess true maka di proses
         * jika Response null atau IsSuccess false maka menampilkan pesan error
         */
        #endregion
    }
}
