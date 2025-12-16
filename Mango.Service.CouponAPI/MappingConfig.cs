using AutoMapper;
using Mango.Service.CouponAPI.Models;
using Mango.Service.CouponAPI.Models.DTO;

namespace Mango.Service.CouponAPI   
{
    /// <summary>
    /// 
    /// </summary>
    public class MappingConfig 
    {
       public static MapperConfiguration RegisterMaps() 
       {
            var mappingConfig = new MapperConfiguration(config => 
            {
                config.CreateMap<Coupon, CouponDto>();
                config.CreateMap<CouponDto, Coupon>();
            });
            return mappingConfig;
        }
    }           
}
