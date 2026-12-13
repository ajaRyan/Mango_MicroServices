using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Mango.IntegrationTests;

/// <summary>
/// End-to-end integration tests verifying gateway routing, Auth JWT tokens,
/// cross-service cart/coupon/product/order workflows, health checks, and X-Correlation-Id propagation.
/// </summary>
public sealed class CrossServiceIntegrationTests : IClassFixture<MangoTestCluster>
{
    private readonly MangoTestCluster _cluster;

    public CrossServiceIntegrationTests(MangoTestCluster cluster)
    {
        _cluster = cluster;
    }

    [Fact]
    public async Task AllServices_HealthEndpoints_ReturnHealthy()
    {
        var clients = new (string Name, HttpClient Client)[]
        {
            ("Gateway", _cluster.GatewayFactory.CreateClient()),
            ("AuthApi", _cluster.AuthFactory.CreateClient()),
            ("CouponAPI", _cluster.CouponFactory.CreateClient()),
            ("ProductApi", _cluster.ProductFactory.CreateClient()),
            ("ShoppingCartApi", _cluster.CartFactory.CreateClient()),
            ("OrderApi", _cluster.OrderFactory.CreateClient()),
            ("MangoWeb", _cluster.WebFactory.CreateClient())
        };

        foreach (var (name, client) in clients)
        {
            var response = await client.GetAsync("/health");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = await response.Content.ReadAsStringAsync();
            Assert.Contains("Healthy", body, StringComparison.OrdinalIgnoreCase);
            Assert.True(response.Headers.Contains("X-Correlation-Id"), $"{name} did not return X-Correlation-Id");
        }
    }

    [Fact]
    public async Task Gateway_RootEndpoint_ReturnsServiceMetadata()
    {
        using var gateway = _cluster.GatewayFactory.CreateClient();
        var response = await gateway.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Mango.GateAwaySolution", doc.RootElement.GetProperty("service").GetString());
        Assert.Equal("Running", doc.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Auth_Gateway_CrossServiceFlow_EndToEnd_Succeeds()
    {
        using var authClient = _cluster.AuthFactory.CreateClient();
        using var gatewayClient = _cluster.GatewayFactory.CreateClient();

        // 1. Register & login Admin and Customer users
        var adminUser = await RegisterAndLoginAsync(authClient, "admin@mango.local", "Admin User", "Admin#1234", "ADMIN");
        var customerA = await RegisterAndLoginAsync(authClient, "custA@mango.local", "Customer A", "Cust#1234", "CUSTOMER");
        var customerB = await RegisterAndLoginAsync(authClient, "custB@mango.local", "Customer B", "Cust#1234", "CUSTOMER");

        // 2. Unauthenticated write to Coupon/Product via Gateway must return 401
        var unauthCoupon = await gatewayClient.PostAsJsonAsync("/api/Coupon", new
        {
            couponCode = "UNAUTH10",
            discountAmount = 10,
            minDiscount = 20
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unauthCoupon.StatusCode);

        // 3. Non-admin customer calling Admin endpoint via Gateway must return 403
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        var forbiddenProduct = await gatewayClient.PostAsJsonAsync("/api/product", new
        {
            productName = "Blocked",
            price = 9.99,
            description = "Should fail",
            categoryName = "Entree"
        });
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenProduct.StatusCode);

        // 4. Admin creates Coupon (local Stripe guard skips live API call when key is empty) and Product
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        var couponResp = await gatewayClient.PostAsJsonAsync("/api/Coupon", new
        {
            couponCode = "SAVE10",
            discountAmount = 10,
            minDiscount = 20
        });
        Assert.Equal(HttpStatusCode.OK, couponResp.StatusCode);
        using (var couponDoc = JsonDocument.Parse(await couponResp.Content.ReadAsStringAsync()))
        {
            Assert.True(couponDoc.RootElement.GetProperty("isSuccess").GetBoolean());
        }

        // Create Product using multipart/form-data (matching Mango.Web ProductService contract)
        using var productForm = new MultipartFormDataContent
        {
            { new StringContent("Samosa"), "ProductName" },
            { new StringContent("15"), "Price" },
            { new StringContent("Crispy appetizer"), "Description" },
            { new StringContent("Appetizer"), "CategoryName" }
        };
        var productResp = await gatewayClient.PostAsync("/api/product", productForm);
        Assert.Equal(HttpStatusCode.OK, productResp.StatusCode);
        int productId;
        using (var productDoc = JsonDocument.Parse(await productResp.Content.ReadAsStringAsync()))
        {
            Assert.True(productDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            productId = productDoc.RootElement.GetProperty("result").GetProperty("productId").GetInt32();
        }

        // 5. Customer A upserts cart (Count = 2 -> $30 subtotal) via Gateway
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        var upsertResp = await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 2 } }
        });
        Assert.Equal(HttpStatusCode.OK, upsertResp.StatusCode);

        // 6. Customer A applies SAVE10 coupon -> triggers ShoppingCartApi -> CouponAPI cross-service call
        var applyCouponResp = await gatewayClient.PostAsJsonAsync("/api/Cart/ApplyCoupon", new
        {
            cartHeader = new { userId = customerA.UserId, couponCode = "SAVE10" }
        });
        Assert.Equal(HttpStatusCode.OK, applyCouponResp.StatusCode);
        using (var applyDoc = JsonDocument.Parse(await applyCouponResp.Content.ReadAsStringAsync()))
        {
            Assert.True(applyDoc.RootElement.GetProperty("isSuccess").GetBoolean());
        }

        // 7. Customer A fetches cart -> ShoppingCartApi aggregates ProductApi ($15*2=30) & CouponAPI (-$10 = $20)
        using var cartRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/cart/{customerA.UserId}");
        cartRequest.Headers.Add("X-Correlation-Id", "corr-cart-lookup-123");
        var getCartResp = await gatewayClient.SendAsync(cartRequest);
        Assert.Equal(HttpStatusCode.OK, getCartResp.StatusCode);
        Assert.Equal("corr-cart-lookup-123", getCartResp.Headers.GetValues("X-Correlation-Id").Single());

        var hops = _cluster.CorrelationHops.ToArray();
        Assert.Contains(hops, h => h.Hop == "Gateway->Port7003" && h.CorrelationId == "corr-cart-lookup-123");
        Assert.Contains(hops, h => h.Hop == "CartApi->ProductApi" && h.CorrelationId == "corr-cart-lookup-123");
        Assert.Contains(hops, h => h.Hop == "CartApi->CouponApi" && h.CorrelationId == "corr-cart-lookup-123");

        int cartDetailsId;
        double cartTotal;
        double discount;
        int orderHeaderId;
        using (var cartDoc = JsonDocument.Parse(await getCartResp.Content.ReadAsStringAsync()))
        {
            Assert.True(cartDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            var result = cartDoc.RootElement.GetProperty("result");
            cartTotal = result.GetProperty("cartHeader").GetProperty("cartTotal").GetDouble();
            discount = result.GetProperty("cartHeader").GetProperty("discount").GetDouble();
            cartDetailsId = result.GetProperty("cartDetails")[0].GetProperty("cartDetailsId").GetInt32();
            Assert.Equal(10, discount);
            Assert.Equal(20, cartTotal);

            // 8. Place order via Gateway -> OrderApi
            var createOrderResp = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
            {
                cartHeader = new
                {
                    userId = customerA.UserId,
                    couponCode = "SAVE10",
                    discount,
                    cartTotal,
                    name = "Customer A",
                    phone = "08123456789",
                    email = "custA@mango.local"
                },
                cartDetails = new[]
                {
                    new
                    {
                        cartDetailsId,
                        productId,
                        count = 2,
                        product = new
                        {
                            productId,
                            productName = "Samosa",
                            price = 15.0,
                            description = "Crispy appetizer",
                            categoryName = "Appetizer",
                            imageUrl = ""
                        }
                    }
                }
            });
            Assert.Equal(HttpStatusCode.OK, createOrderResp.StatusCode);
            using var orderDoc = JsonDocument.Parse(await createOrderResp.Content.ReadAsStringAsync());
            orderHeaderId = orderDoc.RootElement.GetProperty("result").GetProperty("orderHeaderId").GetInt32();
        }

        // 9. Customer A removes cart line item via route parameter (/api/Cart/RemoveCart/{id})
        var removeResp = await gatewayClient.PostAsync($"/api/Cart/RemoveCart/{cartDetailsId}", null);
        Assert.Equal(HttpStatusCode.OK, removeResp.StatusCode);
        using (var removeDoc = JsonDocument.Parse(await removeResp.Content.ReadAsStringAsync()))
        {
            Assert.True(removeDoc.RootElement.GetProperty("isSuccess").GetBoolean());
        }

        // 10. Customer A lists their orders via fixed Ocelot GetOrders route
        var customerOrdersResp = await gatewayClient.GetAsync($"/api/order/GetOrders/{customerA.UserId}");
        Assert.Equal(HttpStatusCode.OK, customerOrdersResp.StatusCode);
        using (var ordersDoc = JsonDocument.Parse(await customerOrdersResp.Content.ReadAsStringAsync()))
        {
            Assert.True(ordersDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            var list = ordersDoc.RootElement.GetProperty("result");
            Assert.Equal(1, list.GetArrayLength());
            Assert.Equal(orderHeaderId, list[0].GetProperty("orderHeaderId").GetInt32());
        }

        // 11. IDOR check: Customer B cannot fetch Customer A's order or query Customer A's userId
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerB.Token);
        var crossUserOrdersResp = await gatewayClient.GetAsync($"/api/order/GetOrders/{customerA.UserId}");
        using (var idorListDoc = JsonDocument.Parse(await crossUserOrdersResp.Content.ReadAsStringAsync()))
        {
            Assert.False(idorListDoc.RootElement.GetProperty("isSuccess").GetBoolean());
        }

        var crossOrderResp = await gatewayClient.GetAsync($"/api/order/GetOrder/{orderHeaderId}");
        using (var idorItemDoc = JsonDocument.Parse(await crossOrderResp.Content.ReadAsStringAsync()))
        {
            Assert.False(idorItemDoc.RootElement.GetProperty("isSuccess").GetBoolean());
        }

        // 12. Admin lists all orders without userId and cancels order in local mode (no Stripe key)
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        var adminOrdersResp = await gatewayClient.GetAsync("/api/order/GetOrders");
        Assert.Equal(HttpStatusCode.OK, adminOrdersResp.StatusCode);
        using (var adminDoc = JsonDocument.Parse(await adminOrdersResp.Content.ReadAsStringAsync()))
        {
            Assert.True(adminDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Equal(1, adminDoc.RootElement.GetProperty("result").GetArrayLength());
        }

        var cancelResp = await gatewayClient.PostAsJsonAsync($"/api/order/UpdateOrderStatus/{orderHeaderId}", "Cancelled");
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
        using (var cancelDoc = JsonDocument.Parse(await cancelResp.Content.ReadAsStringAsync()))
        {
            Assert.True(cancelDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Equal("Cancelled", cancelDoc.RootElement.GetProperty("result").GetProperty("status").GetString());
        }

        // 13. Stripe session creation in local mode (empty key) returns controlled failure instead of throwing
        var stripeResp = await gatewayClient.PostAsJsonAsync("/api/order/CreateStripeSession", new
        {
            approvedUrl = "http://localhost/ok",
            cancelUrl = "http://localhost/cancel",
            orderHeader = new
            {
                orderHeaderId,
                userId = customerA.UserId,
                orderTotal = 20.0,
                discount = 10.0,
                couponCode = "SAVE10",
                orderDetails = Array.Empty<object>()
            }
        });
        Assert.Equal(HttpStatusCode.OK, stripeResp.StatusCode);
        using (var stripeDoc = JsonDocument.Parse(await stripeResp.Content.ReadAsStringAsync()))
        {
            Assert.False(stripeDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Contains("Stripe", stripeDoc.RootElement.GetProperty("message").GetString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ExternalLogin_AutoProvisionsCustomerAndReusesAccount()
    {
        var authClient = _cluster.AuthFactory.CreateClient();
        var email = $"oauth-{Guid.NewGuid():N}@mango.test";

        var googleResp = await authClient.PostAsJsonAsync("/api/auth/external-login", new
        {
            provider = "Google",
            providerKey = "google-sub-12345",
            email,
            name = "OAuth Test User"
        });
        Assert.Equal(HttpStatusCode.OK, googleResp.StatusCode);

        string firstUserId;
        using (var doc = JsonDocument.Parse(await googleResp.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("isSuccess").GetBoolean());
            var result = doc.RootElement.GetProperty("result");
            firstUserId = result.GetProperty("user").GetProperty("id").GetString()!;
            Assert.Equal(email, result.GetProperty("user").GetProperty("email").GetString());
            Assert.False(string.IsNullOrWhiteSpace(result.GetProperty("token").GetString()));
        }

        // Linking a second provider (Facebook) with the same email reuses the same user account
        var fbResp = await authClient.PostAsJsonAsync("/api/auth/external-login", new
        {
            provider = "Facebook",
            providerKey = "fb-id-67890",
            email,
            name = "OAuth Test User"
        });
        Assert.Equal(HttpStatusCode.OK, fbResp.StatusCode);

        using (var fbDoc = JsonDocument.Parse(await fbResp.Content.ReadAsStringAsync()))
        {
            Assert.True(fbDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            var result = fbDoc.RootElement.GetProperty("result");
            Assert.Equal(firstUserId, result.GetProperty("user").GetProperty("id").GetString());
            Assert.False(string.IsNullOrWhiteSpace(result.GetProperty("token").GetString()));
        }
    }

    private static async Task<(string UserId, string Token)> RegisterAndLoginAsync(
        HttpClient authClient, string email, string name, string password, string role)
    {
        var regResp = await authClient.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            name,
            phoneNumber = "08123456789",
            password,
            role
        });
        Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);

        var assignResp = await authClient.PostAsJsonAsync("/api/auth/assignRole", new
        {
            email,
            name,
            phoneNumber = "08123456789",
            password,
            role
        });
        Assert.Equal(HttpStatusCode.OK, assignResp.StatusCode);

        var loginResp = await authClient.PostAsJsonAsync("/api/auth/login", new
        {
            username = email,
            password
        });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

        using var doc = JsonDocument.Parse(await loginResp.Content.ReadAsStringAsync());
        Assert.True(doc.RootElement.GetProperty("isSuccess").GetBoolean());
        var result = doc.RootElement.GetProperty("result");
        var userId = result.GetProperty("user").GetProperty("id").GetString()!;
        var token = result.GetProperty("token").GetString()!;
        return (userId, token);
    }
}
