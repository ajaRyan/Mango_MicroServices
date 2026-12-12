using Microsoft.AspNetCore.Authentication;
using System.Net.Http.Headers;

namespace Mango.Service.ShoppingCartApi.Utility
{
    /// <summary>
    /// Class yang bertugas untuk menambahkan token autentikasi ke header permintaan HTTP agar dapat berkomunikasi dengan API backend yang dilindungi.
    /// <Example>
    /// Coupon yang membutuhkan autentikasi token Bearer
    /// </Example>
    /// </summary>
    public class BackEndApiAuthenticationHttpClientHandler : DelegatingHandler
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        public BackEndApiAuthenticationHttpClientHandler(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var context = _httpContextAccessor.HttpContext;
            if (context != null)
            {
                var token = await context.GetTokenAsync("access_token");
                if (string.IsNullOrWhiteSpace(token) &&
                    AuthenticationHeaderValue.TryParse(context.Request.Headers.Authorization.FirstOrDefault(), out var incomingAuth) &&
                    string.Equals(incomingAuth.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
                {
                    token = incomingAuth.Parameter;
                }

                if (!string.IsNullOrWhiteSpace(token))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                }
            }
            return await base.SendAsync(request, cancellationToken);
        }
    }
}
