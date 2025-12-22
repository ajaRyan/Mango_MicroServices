using AutoMapper;
using Mango.Service.CouponAPI.Models;
using Mango.Service.CouponAPI.Models.DTO;

namespace Mango.Service.CouponAPI
{
    /// <summary>
    ///  Mapping configuration untuk Mapping Otomatis antara Coupon dan CouponDto
    /// </summary>
    /// <goals>
    /// 1. Memetakan antara Coupon dan CouponDto
    /// 2. Memudahkan konversi data antara entitas dan DTO
    /// </goals>
    public class MappingConfig
    {
        //Method statis untuk mendaftarkan peta antara Coupon dan CouponDto
        public static MapperConfiguration RegisterMaps()
        {
            // Membuat konfigurasi pemetaan menggunakan AutoMapper dan simpan dalam variabel mappingConfig
            var mappingConfig = new MapperConfiguration(config =>
            {
                //Daftar Map pemetaan Object <> Object
                //Note : Urutan pendaftaran peta tidak penting
                //Note : Pemetaan Properti dilakukan secara otomatis berdasarkan nama properti yang sama
                // Mendaftarkan peta antara CouponDto dan Coupon
                config.CreateMap<CouponDto, Coupon>();
                // Mendaftarkan peta antara Coupon dan CouponDto
                config.CreateMap<Coupon, CouponDto>();
            });
            return mappingConfig;
        }
        //Implementasi di lihat di CouponAPI/Program.cs dan CouponAPI/Controllers/CouponAPIController.cs
    }
}
