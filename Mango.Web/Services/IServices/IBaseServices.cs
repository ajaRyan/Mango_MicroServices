using Mango.Service.CouponAPI.Models.DTO;
using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IBaseServices
    {
        Task<ResponsesDto?> SendAsync(RequestDto requestDto);
    }
}
