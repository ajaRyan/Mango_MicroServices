namespace Mango.Service.ShoppingCartApi.Models.DTO
{
    public class ResponsesDto
    {
        public object? Result { get; set; }
        public bool IsSuccess { get; set; } = true;
        public string Message { get; set; } = "";
    }
}
