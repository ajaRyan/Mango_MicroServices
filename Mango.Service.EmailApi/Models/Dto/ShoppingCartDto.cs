namespace Mango.Service.EmailApi.Models.Dto
{
    public class ShoppingCartDto
    {
        public CartHeaderDto CartHeader { get; set; }
        public IEnumerable<CartDetailsDto>? CartDetails { get; set; }
    }
}
