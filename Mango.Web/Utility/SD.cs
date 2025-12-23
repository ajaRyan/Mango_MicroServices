namespace Mango.Web.Utility
{
    public class SD
    {
        public static string CouponAPIBase { get; set; } = string.Empty;
        public static string AuthApiBase { get; set; } = string.Empty;
        public static string ProductAPIBase { get; set; } = string.Empty;
        public static string ShoppingCartApiBase { get; set; } = string.Empty;

        public const string RoleAdmin = "Admin";
        public const string RoleCustomer = "Customer";
        public const string TokenProvider = "JWToken";

        public enum ApiType
        {
            GET,
            POST,
            PUT,
            DELETE
        }
    }
}
