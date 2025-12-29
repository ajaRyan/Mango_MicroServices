using AutoMapper;
using Mango.Service.OrderApi.Data;
using Mango.Service.OrderApi.Models;
using Mango.Service.OrderApi.Models.Dto;
using Mango.Service.OrderApi.Services.IServices;
using Mango.Service.OrderApi.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Stripe;
using Stripe.Checkout;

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
        [HttpGet("GetOrders")]
        public async Task<ResponsesDto> Gets([FromQuery]string? userId = "")
        {
            try
            {
                IEnumerable<OrderHeader> OrderObj = new List<OrderHeader>();
                if (User.IsInRole(SD.RoleAdmin))
                {
                    OrderObj = _db.OrderHeader.Include(u => u.OrderDetails).OrderByDescending(u => u.OrderHeaderId).ToList();
                }
                else if (!User.IsInRole(SD.RoleAdmin))
                {
                    OrderObj = _db.OrderHeader.Include(u => u.OrderDetails).Where(u => u.UserId == userId).ToList();
                }
                else
                {
                    _response.IsSuccess = false;
                    _response.Message = "You are not authorized to access this resource.";
                    return _response;

                }
                _response.Result = _mapper.Map<IEnumerable<OrderHeaderDto>>(OrderObj);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;

        }


        [Authorize]
        [HttpGet("GetOrder/{orderId:int}")]
        public async Task<ResponsesDto> Get(int orderId)
        {
            try
            {
                OrderHeader? OrderObj = new OrderHeader();
                OrderObj =  _db.OrderHeader.Include(u => u.OrderDetails).FirstOrDefault(u => u.OrderHeaderId == orderId);
                _response.Result = _mapper.Map<OrderHeaderDto>(OrderObj);
            }
            catch (Exception ex)
            {
                _response.IsSuccess = false;
                _response.Message = ex.Message;
            }
            return _response;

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
            catch (Exception ex)
            {
                _response.Result = false;
                _response.Message = ex.Message;

            }
            return _response;
        }

        [Authorize]
        [HttpPost("CreateStripeSession")]
        public async Task<ResponsesDto> CreateStripeSession(StripeRequestDto stripeRequestDto)
        {
            try
            {

                var options = new Stripe.Checkout.SessionCreateOptions
                {
                    SuccessUrl = stripeRequestDto.ApprovedUrl,
                    CancelUrl = stripeRequestDto.CancelUrl,
                    LineItems = new List<Stripe.Checkout.SessionLineItemOptions>(),
                    Mode = "payment",

                };

                var DiscountsObj = new List<SessionDiscountOptions>
                {
                    new SessionDiscountOptions
                    {
                        Coupon = stripeRequestDto.OrderHeader.CouponCode
                    }
                };

                foreach (var item in stripeRequestDto.OrderHeader.OrderDetails)
                {
                    var sessionLineItem = new SessionLineItemOptions
                    {
                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            UnitAmount = (long)(item.ProductPrice * 100),
                            Currency = "usd",
                            ProductData = new SessionLineItemPriceDataProductDataOptions
                            {
                                Name = item.ProductName,
                            }
                        },
                        Quantity = item.Count
                    };
                    options.LineItems.Add(sessionLineItem);

                }
                if (stripeRequestDto.OrderHeader.Discount > 0)
                {
                    options.Discounts = DiscountsObj;
                }

                var service = new SessionService();
                Session session = service.Create(options);

                stripeRequestDto.StripeSessionUrl = session.Url;
                OrderHeader orderHeader = _db.OrderHeader.First(u => u.OrderHeaderId == stripeRequestDto.OrderHeader.OrderHeaderId);
                orderHeader.StripeSessionId = session.Id;
                _db.SaveChanges();

                _response.Result = stripeRequestDto;
            }
            catch (Exception ex)
            {
                _response.Result = false;
                _response.Message = ex.Message;
            }
            return _response;
        }

        [Authorize]
        [HttpPost("ValidateStripeSession/{orderHeaderId:int}")]
        public async Task<ResponsesDto> ValidateStripeSession(int orderHeaderId)
        {
            try
            {

                OrderHeader orderHeader = _db.OrderHeader.First(u => u.OrderHeaderId == orderHeaderId);

                var service = new SessionService();
                Session session = service.Get(orderHeader.StripeSessionId);

                var paymentIntentService = new PaymentIntentService();
                PaymentIntent paymentIntent = paymentIntentService.Get(session.PaymentIntentId);

                if (paymentIntent.Status.ToLower() == "succeeded")
                {
                    orderHeader.Status = SD.Status_Approved;
                    orderHeader.PaymentIntentId = paymentIntent.Id;
                    _db.SaveChanges();

                    _response.Result = _mapper.Map<OrderHeaderDto>(orderHeader);
                }


            }
            catch (Exception ex)
            {
                _response.Result = false;
                _response.Message = ex.Message;
            }
            return _response;
        }

        [Authorize]
        [HttpPost("UpdateOrderStatus/{orderId:int}")]
        public async Task<ResponsesDto> UpdateOrderStatus(int orderId, [FromBody] string newStatus)
        {
            try
            {
                OrderHeader orderHeader = _db.OrderHeader.First(u => u.OrderHeaderId == orderId);
                if (orderHeader != null)
                {
                    if (newStatus == SD.Status_Cancelled)
                    {
                        var option = new RefundCreateOptions()
                        {
                            Reason = RefundReasons.RequestedByCustomer,
                            PaymentIntent = orderHeader.PaymentIntentId
                        };
                        var service = new RefundService();
                        Refund refund = service.Create(option);

                        orderHeader.Status = SD.Status_Refund;
                    }
                    else
                    {
                        orderHeader.Status = newStatus;

                    }
                    _db.OrderHeader.Update(orderHeader);
                    _db.SaveChanges();
                }
                else
                {
                    _response.Result = false;
                    _response.Message = "Order Not Found";
                    return _response;
                }
            }
            catch (Exception ex)
            {
                _response.Result = false;
                _response.Message = ex.Message;
            }
            return _response;
        }
    }
}
