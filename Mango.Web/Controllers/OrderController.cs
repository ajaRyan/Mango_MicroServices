using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

namespace Mango.Web.Controllers
{
    [Authorize]
    public class OrderController : Controller
    {
        private readonly IOrderService _orderService;
        
        public OrderController(IOrderService orderService)
        {
            _orderService = orderService;
        }
        public IActionResult OrderIndex()
        {
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> OrderDetails(int id)
        {
            OrderHeaderDto orderHeader = new();
            string? user = User.FindFirstValue(JwtRegisteredClaimNames.Sub);

            ResponsesDto? response = await _orderService.GetOrderAsync(id);
            if (response != null && response.IsSuccess)
            {
                string? responseString = Convert.ToString(response.Result);
                orderHeader = JsonConvert.DeserializeObject<OrderHeaderDto>(responseString);
            }
            if(!User.IsInRole(SD.RoleAdmin) && orderHeader.UserId != user)
            {
                return NotFound();
            }

          

            return View(orderHeader);
        }

        [HttpGet]
        [Authorize]
        public async Task<IActionResult> GetAllOrders(string status)
        {
            IEnumerable<OrderHeaderDto>? orderheader = null;

            string? userId = string.Empty;
            if (!User.IsInRole(SD.RoleAdmin))
            {
                userId = User.Claims.Where(u => u.Type == JwtRegisteredClaimNames.Sub)?.FirstOrDefault()?.Value;
                if(userId == null)
                {
                    return Unauthorized();
                }
            }
            ResponsesDto? response = await _orderService.GetAllOrderAsync(userId);
            if (response != null && response.IsSuccess)
            {
                string? responseString = Convert.ToString(response.Result);
                orderheader = JsonConvert.DeserializeObject<IEnumerable<OrderHeaderDto>>(responseString);
                switch (status)
                {
                    case "approved":
                        orderheader = orderheader.Where(u => u.Status == SD.Status_Approved);
                        break;
                    case "inProccess":
                        orderheader = orderheader.Where(u => u.Status == SD.Status_InProcess);
                        break;
                    case "cancelled":
                        orderheader = orderheader.Where(u => u.Status == SD.Status_Cancelled);
                        break;
                        case "pending":
                            orderheader = orderheader.Where(u => u.Status == SD.Status_Pending);
                            break;
                        case "completed":
                            orderheader = orderheader.Where(u => u.Status == SD.Status_Completed);
                            break;
                    default:
                        break;
                }
            }
            else
            {
                orderheader = new List<OrderHeaderDto>();
            }


            return Json(new { data = orderheader });
        }
        [HttpPost]
        [Authorize(Roles = SD.RoleAdmin)]
        public async Task<IActionResult> ReadyForPickup(int id)
        {
            ResponsesDto response = await _orderService.UpdateOrderStatusAsync(id, SD.Status_InProcess);
            if(response.IsSuccess == false)
            {
                TempData["error"] = response.Message;
            }
            TempData["success"] = "Order is ready for pickup.";
            return RedirectToAction(nameof(OrderIndex));

        }
        [HttpPost]
        [Authorize(Roles = SD.RoleAdmin)]
        public async Task<IActionResult> CancelOrder(int id)
        {
            ResponsesDto response = await _orderService.UpdateOrderStatusAsync(id, SD.Status_Cancelled);
            if (response.IsSuccess == false)
            {
                TempData["error"] = response.Message;
            }
            TempData["success"] = "Order has been cancelled.";
            return RedirectToAction(nameof(OrderIndex));

        }
        [HttpPost]
        [Authorize(Roles = SD.RoleAdmin)]
        public async Task<IActionResult> CompleteOrder(int id)
        {
            ResponsesDto response = await _orderService.UpdateOrderStatusAsync(id, SD.Status_Completed);
            if (response.IsSuccess == false)
            {
                TempData["error"] = response.Message;
            }
            TempData["success"] = "Order has been completed.";
            return RedirectToAction(nameof(OrderIndex));

        }
    }
}
