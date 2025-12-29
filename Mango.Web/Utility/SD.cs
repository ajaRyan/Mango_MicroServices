namespace Mango.Web.Utility
{
    public class SD
    {
        public static string CouponAPIBase { get; set; } = string.Empty;
        public static string AuthApiBase { get; set; } = string.Empty;
        public static string ProductAPIBase { get; set; } = string.Empty;
        public static string ShoppingCartApiBase { get; set; } = string.Empty;
        public static string OrderAPIBase { get; set; } = string.Empty;
        public const string Status_Pending = "PENDING";
        public const string Status_Approved = "APPROVED";
        public const string Status_InProcess = "INPROCESS";
        public const string Status_Completed = "COMPLETED";
        public const string Status_Refund = "REFUNDED";
        public const string Status_Cancelled = "CANCELLED";

        public const string RoleAdmin = "ADMIN";
        public const string RoleCustomer = "CUSTOMER";
        public const string TokenProvider = "JWToken";

        public enum ApiType
        {
            GET,
            POST,
            PUT,
            DELETE
        }

        public enum ContentType
        {
            Json,
            MultipartFormData
        }
    }
}
