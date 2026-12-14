namespace Mango.Service.ShoppingCartApi.Models.Dto
{
    public class ShoppingCartDto
    {
        public CartHeaderDto CartHeader { get; set; } = new();
        public IEnumerable<CartDetailsDto> CartDetails { get; set; } = new List<CartDetailsDto>();
        public List<int>? SelectedCartDetailsIds { get; set; }
    }
}
