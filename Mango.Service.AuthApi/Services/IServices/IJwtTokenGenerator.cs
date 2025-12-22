using Mango.Service.AuthApi.Models;

namespace Mango.Service.AuthApi.Services.IServices
{
    public interface IJwtTokenGenerator
    {
        public string GenerateToken(ApplicationUser applicationUser, IEnumerable<string> roles);
       
    }
}
