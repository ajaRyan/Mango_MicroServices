using AutoMapper;
using Mango.Service.OrderApi.Data;
using Mango.Service.OrderApi.Models;
using Mango.Service.OrderApi.Models.Dto;
using Mango.Service.OrderApi.Services.IServices;
using Mango.Service.OrderApi.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Mango.Service.OrderApi.Controllers
{
    [Route("api/orderApi")]
    [ApiController]
    public class OrderController : ControllerBase
    {
        private readonly IMapper _mapper;
        private readonly ResponsesDto _response;
        private readonly IProductService _productService;
        private readonly ApplicationDbContext _db;
        public OrderController(IMapper mapper, IProductService productService, ApplicationDbContext db)
        {
            _db = db;
            _mapper = mapper;
            _response = new();
            _productService = productService;
        }

        [Authorize]
        [HttpPost("CreateOrder")]
        public async Task<ResponsesDto> CreateOrder([FromBody] ShoppingCartDto cartDto)
        {
            try
            {
                //Buat Object OrderHeader Dto dengan data from Body cartDto
                var orderHeaderDto = _mapper.Map<OrderHeaderDto>(cartDto.CartHeader);
                //Buat List Of Objecy OrderDetailsDto dengan Data form Body cartDto.cartDetails
                var orderDetailsDto = _mapper.Map<IEnumerable<OrderDetailsDto>>(cartDto.CartDetails);
                
                //Data yang gak otomatis automapper -> Isi Manual HardCode
                orderHeaderDto.OrderTime = DateTime.Now;
                orderHeaderDto.Status = SD.Status_Pending;
                orderHeaderDto.OrderDetails = orderDetailsDto;
                
                //Buat Objecty OrderHeader Non Dto
                var orderHeader = _mapper.Map<OrderHeader>(orderHeaderDto);
                //Add object order Header ke DB
                await _db.OrderHeader.AddAsync(orderHeader);
                await _db.SaveChangesAsync();

                //Set Id Order Header Dengan Data dari database
                orderHeaderDto.OrderHeaderId = orderHeader.OrderHeaderId;

                //Response Config Untuk Return
                _response.Result = orderHeaderDto;
                _response.Message = "Order Created";

            }
            catch(Exception ex)
            {
                _response.Result = false;
                _response.Message = ex.Message;
               
            }
            return _response;
        }
    }
}
