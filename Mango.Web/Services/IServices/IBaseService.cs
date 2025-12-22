using Mango.Web.Models;

namespace Mango.Web.Services.IServices
{
    public interface IBaseService
    {
        Task<ResponsesDto?> SendAsync(RequestDto requestDto, bool withBearer = true);
    }
}
