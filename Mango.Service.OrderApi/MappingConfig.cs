using AutoMapper;
using Mango.Service.OrderApi.Models;
using Mango.Service.OrderApi.Models.Dto;



namespace Mango.Service.OrderApi
{
    public class MappingConfig
    {
        public static MapperConfiguration RegisterMaps()
        {
            var mappingConfig = new MapperConfiguration(config =>
            {
                config.CreateMap<OrderHeaderDto, CartHeaderDto>()
                //Mengatur Data CartTotal dan OrderTotal agar sesuai
                //Note: ForMember digunakan untuk memetakan properti yang memiliki nama berbeda
                .ForMember(dest => dest.CartTotal, src => src.MapFrom(x => x.OrderTotal))
                .ReverseMap();

                config.CreateMap<CartDetailsDto, OrderDetailsDto>()
                //Mengatur Data ProductName dan ProductPrice agar sesuai
                .ForMember(dest => dest.ProductName, src => src.MapFrom(x => x.Product.ProductName))
                //Mengatur Data ProductName dan ProductPrice agar sesuai
                .ForMember(dest => dest.ProductPrice, src => src.MapFrom(x => x.Product.Price));

                config.CreateMap<OrderDetailsDto, CartDetailsDto>();

                config.CreateMap<OrderHeader, OrderHeaderDto>().ReverseMap();
                config.CreateMap<OrderDetails, OrderDetailsDto>().ReverseMap();
            });
            return mappingConfig;
        }
    }
}
