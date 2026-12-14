using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using System.Text;

namespace Mango.Web.Services
{
    public class TokenProvider : ITokenProvider
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        public TokenProvider(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }
        public void ClearToken()
        {
            // Remove Token dari Coockies dengan key yang sama
            _httpContextAccessor.HttpContext.Response.Cookies.Delete(SD.TokenProvider);
        }

        public string? GetToken()
        {
            // Ambil Token dari Coockies dengan key SD.TokenProvider
            string? token = null;
            // TryGetValue mengembalikan boolean apakah token ditemukan atau tidak
            bool HasToken = _httpContextAccessor.HttpContext.Request.Cookies.TryGetValue(SD.TokenProvider, out token);
            return HasToken is true ? token : null;
        }

        public void SetToken(string token)
        {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext == null)
            {
                return;
            }

            //Add Token ke Coockies dengan key SD.TokenProvider
            httpContext.Response.Cookies.Append(SD.TokenProvider, token, new CookieOptions
            {
                HttpOnly = true,
                Secure = httpContext.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                Expires = DateTimeOffset.UtcNow.AddMinutes(30)
            });
        }
    }
}
