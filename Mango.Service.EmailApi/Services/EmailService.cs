using Mango.Service.EmailApi.Data;
using Mango.Service.EmailApi.Models.Dto;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace Mango.Service.EmailApi.Services
{
    public class EmailService : IEmailService
    {
        private DbContextOptions<ApplicationDbContext> _dbContextOptions;

        public EmailService(DbContextOptions<ApplicationDbContext> dbContextOptions)
        {
            _dbContextOptions = dbContextOptions;
        }

        public async Task EmailCartLog(ShoppingCartDto cartDto)
        {
            StringBuilder message = new StringBuilder();
            message.AppendLine("<br>Cart Email Requested</br>");
            message.AppendLine("<br>------------------------------------</br>");
            message.AppendLine("<br>Total: " + cartDto.CartHeader.CartTotal + "</br>");
            message.AppendLine("<br>------------------------------------</br>");
            message.AppendLine("<ul>");
            foreach (var detail in cartDto.CartDetails!)
            {
                message.AppendLine("<li>");
                message.AppendLine("Product Name: " + "x" + detail.Count);
                message.AppendLine("</li>");
            }
            message.AppendLine("</ul>");

            await LogEmail(message.ToString(), cartDto.CartHeader.Email);

        }

        private async Task<bool> LogEmail(string message, string email)
        {
            using (var db = new ApplicationDbContext(_dbContextOptions))
            {
                try
                {
                    var emailLog = new Models.EmailLogger()
                    {
                        Email = email,
                        Message = message,
                        EmailSent = DateTime.Now    
                    };
                   await using var _db = new ApplicationDbContext(_dbContextOptions);
                    await db.EmailLogs.AddAsync(emailLog);
                    await db.SaveChangesAsync();
                    return true;

                }
                catch (Exception)
                {
                    return false;
                }
                
            }
        }
    }
}
