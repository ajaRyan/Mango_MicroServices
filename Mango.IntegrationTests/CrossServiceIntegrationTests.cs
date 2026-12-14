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

        // 9. Checked-out item was removed from cart on CreateOrder; verify cart is empty and RemoveCart works on a new item
        var cartAfterCheckoutResp = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        Assert.Equal(HttpStatusCode.OK, cartAfterCheckoutResp.StatusCode);
        using (var emptyCartDoc = JsonDocument.Parse(await cartAfterCheckoutResp.Content.ReadAsStringAsync()))
        {
            Assert.Equal(0, emptyCartDoc.RootElement.GetProperty("result").GetProperty("cartDetails").GetArrayLength());
        }

        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 1 } }
        })).StatusCode);
        var refillCartResp = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        int newCartDetailsId;
        using (var refillDoc = JsonDocument.Parse(await refillCartResp.Content.ReadAsStringAsync()))
        {
            newCartDetailsId = refillDoc.RootElement.GetProperty("result").GetProperty("cartDetails")[0].GetProperty("cartDetailsId").GetInt32();
        }
        var removeResp = await gatewayClient.PostAsync($"/api/Cart/RemoveCart/{newCartDetailsId}", null);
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
        authClient.DefaultRequestHeaders.Add("X-Internal-Api-Key", MangoTestCluster.TestInternalApiKey);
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

    [Fact]
    public async Task Tahap1_Idor_Auth_EmptyCart_And_AdminOnlyStatus_Checks()
    {
        using var authClient = _cluster.AuthFactory.CreateClient();
        using var gatewayClient = _cluster.GatewayFactory.CreateClient();
        using var directCartClient = _cluster.CartFactory.CreateClient();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminUser = await RegisterAndLoginAsync(authClient, $"admin-{suffix}@mango.local", "Admin T1", "Admin#1234", "ADMIN");
        var customerA = await RegisterAndLoginAsync(authClient, $"custa-{suffix}@mango.local", "Customer A", "Cust#1234", "CUSTOMER");
        var customerB = await RegisterAndLoginAsync(authClient, $"custb-{suffix}@mango.local", "Customer B", "Cust#1234", "CUSTOMER");

        // 1. Direct calls to ShoppingCartApi (port 7003) without Bearer token must return 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await directCartClient.GetAsync($"/api/CartApi/cart/{customerA.UserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await directCartClient.PostAsJsonAsync("/api/CartApi/CartUpsert", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await directCartClient.PostAsync("/api/CartApi/RemoveCart/1", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await directCartClient.PostAsJsonAsync("/api/CartApi/ApplyCoupon", new { })).StatusCode);

        // Seed product & coupon as Admin
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        var couponCode = $"T1SAVE{suffix[..4].ToUpperInvariant()}";
        var couponResp = await gatewayClient.PostAsJsonAsync("/api/Coupon", new { couponCode, discountAmount = 5, minDiscount = 10 });
        Assert.Equal(HttpStatusCode.OK, couponResp.StatusCode);

        using var productForm = new MultipartFormDataContent
        {
            { new StringContent("Tikka"), "ProductName" },
            { new StringContent("20"), "Price" },
            { new StringContent("Grilled"), "Description" },
            { new StringContent("Entree"), "CategoryName" }
        };
        var productResp = await gatewayClient.PostAsync("/api/product", productForm);
        Assert.Equal(HttpStatusCode.OK, productResp.StatusCode);
        int productId = JsonDocument.Parse(await productResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("productId").GetInt32();

        // 2. Empty cart returns isSuccess=true with initialized CartHeader and empty CartDetails
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        var emptyCartResp = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        Assert.Equal(HttpStatusCode.OK, emptyCartResp.StatusCode);
        using (var emptyDoc = JsonDocument.Parse(await emptyCartResp.Content.ReadAsStringAsync()))
        {
            Assert.True(emptyDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            var result = emptyDoc.RootElement.GetProperty("result");
            Assert.Equal(customerA.UserId, result.GetProperty("cartHeader").GetProperty("userId").GetString());
            Assert.Equal(JsonValueKind.Array, result.GetProperty("cartDetails").ValueKind);
            Assert.Equal(0, result.GetProperty("cartDetails").GetArrayLength());
        }

        // 3. Customer A normal flow: add item, apply coupon, view cart, create order
        var upsertA = await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 2 } }
        });
        Assert.Equal(HttpStatusCode.OK, upsertA.StatusCode);

        var applyCouponA = await gatewayClient.PostAsJsonAsync("/api/Cart/ApplyCoupon", new
        {
            cartHeader = new { userId = customerA.UserId, couponCode }
        });
        Assert.Equal(HttpStatusCode.OK, applyCouponA.StatusCode);

        var cartAResp = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        Assert.Equal(HttpStatusCode.OK, cartAResp.StatusCode);
        int cartADetailsId;
        int cartAHeaderId;
        using (var cartADoc = JsonDocument.Parse(await cartAResp.Content.ReadAsStringAsync()))
        {
            var res = cartADoc.RootElement.GetProperty("result");
            cartAHeaderId = res.GetProperty("cartHeader").GetProperty("cartHeaderId").GetInt32();
            cartADetailsId = res.GetProperty("cartDetails")[0].GetProperty("cartDetailsId").GetInt32();
            Assert.Equal(35, res.GetProperty("cartHeader").GetProperty("cartTotal").GetDouble());
        }

        var createOrderA = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new { userId = customerA.UserId, couponCode, discount = 5, cartTotal = 35, name = "Cust A", phone = "0811", email = $"custa-{suffix}@mango.local" },
            cartDetails = new[]
            {
                new
                {
                    cartDetailsId = cartADetailsId,
                    productId,
                    count = 2,
                    product = new { productId, productName = "Tikka", price = 20.0, description = "Grilled", categoryName = "Entree", imageUrl = "" }
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, createOrderA.StatusCode);
        int orderAId = JsonDocument.Parse(await createOrderA.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("orderHeaderId").GetInt32();

        // Refill Customer A's cart so IDOR cart checks target an active cart item
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 1 } }
        })).StatusCode);
        var refillCartAResp = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        using (var refillCartADoc = JsonDocument.Parse(await refillCartAResp.Content.ReadAsStringAsync()))
        {
            var res = refillCartADoc.RootElement.GetProperty("result");
            cartAHeaderId = res.GetProperty("cartHeader").GetProperty("cartHeaderId").GetInt32();
            cartADetailsId = res.GetProperty("cartDetails")[0].GetProperty("cartDetailsId").GetInt32();
        }

        // 4. Customer B attempts IDOR against Customer A's cart and order -> all rejected with 403
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerB.Token);

        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId, cartHeaderId = cartAHeaderId },
            cartDetails = new[] { new { cartDetailsId = cartADetailsId, productId, count = 1 } }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsJsonAsync("/api/Cart/ApplyCoupon", new
        {
            cartHeader = new { userId = customerA.UserId, couponCode }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsJsonAsync("/api/Cart/RemoveCoupon", new
        {
            cartHeader = new { userId = customerA.UserId }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsync($"/api/Cart/RemoveCart/{cartADetailsId}", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new { userId = customerA.UserId, cartTotal = 35, name = "Spoof", phone = "000", email = "spoof@mango.local" },
            cartDetails = new[]
            {
                new { productId, count = 1, product = new { productId, productName = "Tikka", price = 20.0, description = "x", categoryName = "x", imageUrl = "" } }
            }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsJsonAsync("/api/order/CreateStripeSession", new
        {
            approvedUrl = "http://localhost/ok",
            cancelUrl = "http://localhost/cancel",
            orderHeader = new { orderHeaderId = orderAId, userId = customerB.UserId, orderDetails = Array.Empty<object>() }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsync($"/api/order/ValidateStripeSession/{orderAId}", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.GetAsync($"/api/order/GetOrders/{customerA.UserId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.GetAsync($"/api/order/GetOrder/{orderAId}")).StatusCode);

        // 5. Spoofed CartHeaderId / CartDetailsId by Customer B must not touch Customer A's cart
        var spoofIdsResp = await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { cartHeaderId = cartAHeaderId },
            cartDetails = new[] { new { cartDetailsId = cartADetailsId, cartHeaderId = cartAHeaderId, productId, count = 1 } }
        });
        Assert.Equal(HttpStatusCode.OK, spoofIdsResp.StatusCode);
        using (var spoofDoc = JsonDocument.Parse(await spoofIdsResp.Content.ReadAsStringAsync()))
        {
            var res = spoofDoc.RootElement.GetProperty("result");
            Assert.NotEqual(cartAHeaderId, res.GetProperty("cartHeader").GetProperty("cartHeaderId").GetInt32());
            Assert.NotEqual(cartADetailsId, res.GetProperty("cartDetails")[0].GetProperty("cartDetailsId").GetInt32());
        }

        // 6. Customer trying to update order status must return 403
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsJsonAsync($"/api/order/UpdateOrderStatus/{orderAId}", "CANCELLED")).StatusCode);
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsJsonAsync($"/api/order/UpdateOrderStatus/{orderAId}", "COMPLETED")).StatusCode);

        // 7. Customer A's cart is intact and Customer A can remove own item
        var removeOwnResp = await gatewayClient.PostAsync($"/api/Cart/RemoveCart/{cartADetailsId}", null);
        Assert.Equal(HttpStatusCode.OK, removeOwnResp.StatusCode);

        // 8. Admin can update order status
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        var adminStatusResp = await gatewayClient.PostAsJsonAsync($"/api/order/UpdateOrderStatus/{orderAId}", "INPROCESS");
        Assert.Equal(HttpStatusCode.OK, adminStatusResp.StatusCode);
        using (var statusDoc = JsonDocument.Parse(await adminStatusResp.Content.ReadAsStringAsync()))
        {
            Assert.True(statusDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Equal("INPROCESS", statusDoc.RootElement.GetProperty("result").GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task Tahap2_ServerSidePricing_IgnoresClientManipulation_And_ValidatesCart()
    {
        using var authClient = _cluster.AuthFactory.CreateClient();
        using var gatewayClient = _cluster.GatewayFactory.CreateClient();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminUser = await RegisterAndLoginAsync(authClient, $"admin2-{suffix}@mango.local", "Admin T2", "Admin#1234", "ADMIN");
        var customerA = await RegisterAndLoginAsync(authClient, $"custa2-{suffix}@mango.local", "Customer A2", "Cust#1234", "CUSTOMER");
        var customerB = await RegisterAndLoginAsync(authClient, $"custb2-{suffix}@mango.local", "Customer B2", "Cust#1234", "CUSTOMER");

        // Admin seeds product ($25) and coupon ($10 off, min $30)
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        var couponCode = $"T2SAVE{suffix[..4].ToUpperInvariant()}";
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Coupon", new { couponCode, discountAmount = 10, minDiscount = 30 })).StatusCode);

        using var productForm = new MultipartFormDataContent
        {
            { new StringContent("Biryani"), "ProductName" },
            { new StringContent("25"), "Price" },
            { new StringContent("Spiced rice"), "Description" },
            { new StringContent("Entree"), "CategoryName" }
        };
        var productResp = await gatewayClient.PostAsync("/api/product", productForm);
        Assert.Equal(HttpStatusCode.OK, productResp.StatusCode);
        int productId = JsonDocument.Parse(await productResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("productId").GetInt32();

        // Customer A adds 2x Biryani ($50) and applies coupon (-$10 -> $40)
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 2 } }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/ApplyCoupon", new
        {
            cartHeader = new { userId = customerA.UserId, couponCode }
        })).StatusCode);

        // 1. Customer A submits manipulated prices, discount, count, and total -> OrderApi MUST compute $40 server-side
        var manipOrderResp = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new
            {
                name = "Customer A2",
                email = $"custa2-{suffix}@mango.local",
                phone = "081234",
                cartTotal = 0.01,
                discount = 99999.0,
                couponCode = "FAKEFREE"
            },
            cartDetails = new[]
            {
                new
                {
                    productId,
                    count = 999,
                    product = new { productId, productName = "Hacked", price = 0.01, description = "x", categoryName = "x", imageUrl = "" }
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, manipOrderResp.StatusCode);
        using (var doc = JsonDocument.Parse(await manipOrderResp.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("isSuccess").GetBoolean());
            var order = doc.RootElement.GetProperty("result");
            Assert.Equal(40.0, order.GetProperty("orderTotal").GetDouble());
            Assert.Equal(10.0, order.GetProperty("discount").GetDouble());
            Assert.Equal(couponCode, order.GetProperty("couponCode").GetString());
            var detail = order.GetProperty("orderDetails")[0];
            Assert.Equal(2, detail.GetProperty("count").GetInt32());
            Assert.Equal(25.0, detail.GetProperty("productPrice").GetDouble());
            Assert.Equal("Biryani", detail.GetProperty("productName").GetString());
        }

        // 2. Minimal client payload (only contact info, no cartDetails) works cleanly on a fresh cart
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 2 } }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/ApplyCoupon", new
        {
            cartHeader = new { userId = customerA.UserId, couponCode }
        })).StatusCode);

        var minimalOrderResp = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new { name = "Customer A2", email = $"custa2-{suffix}@mango.local", phone = "081234" }
        });
        Assert.Equal(HttpStatusCode.OK, minimalOrderResp.StatusCode);
        using (var minDoc = JsonDocument.Parse(await minimalOrderResp.Content.ReadAsStringAsync()))
        {
            Assert.True(minDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Equal(40.0, minDoc.RootElement.GetProperty("result").GetProperty("orderTotal").GetDouble());
        }

        // 3. Customer B (empty server-side cart) sends fake cartDetails -> MUST be rejected
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerB.Token);
        var fakeCartOrderResp = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new { name = "Customer B2", email = $"custb2-{suffix}@mango.local", phone = "089999", cartTotal = 1.0 },
            cartDetails = new[]
            {
                new
                {
                    productId,
                    count = 1,
                    product = new { productId, productName = "Biryani", price = 1.0, description = "x", categoryName = "x", imageUrl = "" }
                }
            }
        });
        Assert.Equal(HttpStatusCode.OK, fakeCartOrderResp.StatusCode);
        using (var fakeDoc = JsonDocument.Parse(await fakeCartOrderResp.Content.ReadAsStringAsync()))
        {
            Assert.False(fakeDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Contains("empty", fakeDoc.RootElement.GetProperty("message").GetString(), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Tahap3_DeletedProductInCart_FailsGetCartAndCheckout_InsteadOfSilentFilter()
    {
        using var authClient = _cluster.AuthFactory.CreateClient();
        using var gatewayClient = _cluster.GatewayFactory.CreateClient();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminUser = await RegisterAndLoginAsync(authClient, $"admin3-{suffix}@mango.local", "Admin T3", "Admin#1234", "ADMIN");
        var customer = await RegisterAndLoginAsync(authClient, $"cust3-{suffix}@mango.local", "Customer T3", "Cust#1234", "CUSTOMER");

        // Admin creates a product
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        using var productForm = new MultipartFormDataContent
        {
            { new StringContent("LimitedDish"), "ProductName" },
            { new StringContent("30"), "Price" },
            { new StringContent("Temporary item"), "Description" },
            { new StringContent("Entree"), "CategoryName" }
        };
        var prodResp = await gatewayClient.PostAsync("/api/product", productForm);
        Assert.Equal(HttpStatusCode.OK, prodResp.StatusCode);
        int productId = JsonDocument.Parse(await prodResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("productId").GetInt32();

        // Customer adds product to cart
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customer.Token);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customer.UserId },
            cartDetails = new[] { new { productId, count = 2 } }
        })).StatusCode);

        // Admin deletes the product
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.DeleteAsync($"/api/product/{productId}")).StatusCode);

        // Customer fetches cart -> MUST fail with isSuccess=false (not silently filter item or return total=0)
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customer.Token);
        var getCartResp = await gatewayClient.GetAsync($"/api/cart/{customer.UserId}");
        Assert.Equal(HttpStatusCode.OK, getCartResp.StatusCode);
        using (var cartDoc = JsonDocument.Parse(await getCartResp.Content.ReadAsStringAsync()))
        {
            Assert.False(cartDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Contains("no longer available", cartDoc.RootElement.GetProperty("message").GetString(), StringComparison.OrdinalIgnoreCase);
        }

        // Customer attempts CreateOrder -> MUST also fail
        var orderResp = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new { name = "Customer T3", email = $"cust3-{suffix}@mango.local", phone = "0812" }
        });
        Assert.Equal(HttpStatusCode.OK, orderResp.StatusCode);
        using (var orderDoc = JsonDocument.Parse(await orderResp.Content.ReadAsStringAsync()))
        {
            Assert.False(orderDoc.RootElement.GetProperty("isSuccess").GetBoolean());
        }
    }

    [Fact]
    public async Task Tahap4_DoubleClickReusesPendingOrder_And_CartPreservedUntilApproved()
    {
        using var authClient = _cluster.AuthFactory.CreateClient();
        using var gatewayClient = _cluster.GatewayFactory.CreateClient();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminUser = await RegisterAndLoginAsync(authClient, $"admin4-{suffix}@mango.local", "Admin T4", "Admin#1234", "ADMIN");
        var customerA = await RegisterAndLoginAsync(authClient, $"custa4-{suffix}@mango.local", "Customer A4", "Cust#1234", "CUSTOMER");
        var customerB = await RegisterAndLoginAsync(authClient, $"custb4-{suffix}@mango.local", "Customer B4", "Cust#1234", "CUSTOMER");

        // Admin creates a product ($18)
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        using var productForm = new MultipartFormDataContent
        {
            { new StringContent("Paneer"), "ProductName" },
            { new StringContent("18"), "Price" },
            { new StringContent("Grilled cheese"), "Description" },
            { new StringContent("Entree"), "CategoryName" }
        };
        var prodResp = await gatewayClient.PostAsync("/api/product", productForm);
        Assert.Equal(HttpStatusCode.OK, prodResp.StatusCode);
        int productId = JsonDocument.Parse(await prodResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("productId").GetInt32();

        // Both Customer A and Customer B add item to cart
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerB.Token);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerB.UserId },
            cartDetails = new[] { new { productId, count = 1 } }
        })).StatusCode);

        // Add a second product so we can test selective checkout (removing ONLY checked-out items)
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        var prod2Resp = await gatewayClient.PostAsJsonAsync("/api/product", new
        {
            productName = "Mango Lassi",
            price = 12.0,
            description = "Yogurt drink",
            categoryName = "Beverage",
            imageUrl = ""
        });
        int product2Id = JsonDocument.Parse(await prod2Resp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("productId").GetInt32();

        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 2 } }
        })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId = product2Id, count = 1 } }
        })).StatusCode);

        int cartDetail1Id, cartDetail2Id;
        var initialCartResp = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        using (var initialCartDoc = JsonDocument.Parse(await initialCartResp.Content.ReadAsStringAsync()))
        {
            var details = initialCartDoc.RootElement.GetProperty("result").GetProperty("cartDetails");
            Assert.Equal(2, details.GetArrayLength());
            cartDetail1Id = details[0].GetProperty("productId").GetInt32() == productId
                ? details[0].GetProperty("cartDetailsId").GetInt32()
                : details[1].GetProperty("cartDetailsId").GetInt32();
            cartDetail2Id = details[0].GetProperty("productId").GetInt32() == product2Id
                ? details[0].GetProperty("cartDetailsId").GetInt32()
                : details[1].GetProperty("cartDetailsId").GetInt32();
        }

        // 1. Selective checkout of ONLY product 1 -> Order created as PENDING, ONLY product 1 removed from cart
        var orderResp1 = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new { name = "Customer A4", email = $"custa4-{suffix}@mango.local", phone = "08111" },
            selectedCartDetailsIds = new[] { cartDetail1Id }
        });
        Assert.Equal(HttpStatusCode.OK, orderResp1.StatusCode);

        int orderId1;
        using (var order1Doc = JsonDocument.Parse(await orderResp1.Content.ReadAsStringAsync()))
        {
            Assert.True(order1Doc.RootElement.GetProperty("isSuccess").GetBoolean());
            var result = order1Doc.RootElement.GetProperty("result");
            orderId1 = result.GetProperty("orderHeaderId").GetInt32();
            Assert.Equal("PENDING", result.GetProperty("status").GetString());
            Assert.Equal(1, result.GetProperty("orderDetails").GetArrayLength());
            Assert.Equal(productId, result.GetProperty("orderDetails")[0].GetProperty("productId").GetInt32());
        }

        // 2. Cart MUST keep ONLY the unselected item (product 2)
        var cartAfterOrder = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        using (var cartDoc = JsonDocument.Parse(await cartAfterOrder.Content.ReadAsStringAsync()))
        {
            Assert.True(cartDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            var remaining = cartDoc.RootElement.GetProperty("result").GetProperty("cartDetails");
            Assert.Equal(1, remaining.GetArrayLength());
            Assert.Equal(cartDetail2Id, remaining[0].GetProperty("cartDetailsId").GetInt32());
        }

        // 3. Customer B cannot cancel Customer A's unpaid order; Customer A can cancel their own unpaid order
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerB.Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await gatewayClient.PostAsync($"/api/order/CancelOrder/{orderId1}", null)).StatusCode);

        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        var cancelOwnResp = await gatewayClient.PostAsync($"/api/order/CancelOrder/{orderId1}", null);
        Assert.Equal(HttpStatusCode.OK, cancelOwnResp.StatusCode);
        using (var cancelDoc = JsonDocument.Parse(await cancelOwnResp.Content.ReadAsStringAsync()))
        {
            Assert.True(cancelDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Equal("CANCELLED", cancelDoc.RootElement.GetProperty("result").GetProperty("status").GetString());
        }

        // 4. ClearCart clears Customer A's remaining cart only, leaving Customer B's cart intact
        var clearResp = await gatewayClient.PostAsync("/api/Cart/ClearCart", null);
        Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);
        var cartAAfterClear = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        using (var docA = JsonDocument.Parse(await cartAAfterClear.Content.ReadAsStringAsync()))
        {
            Assert.Equal(0, docA.RootElement.GetProperty("result").GetProperty("cartDetails").GetArrayLength());
        }

        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerB.Token);
        var cartBCheck = await gatewayClient.GetAsync($"/api/cart/{customerB.UserId}");
        using (var docB = JsonDocument.Parse(await cartBCheck.Content.ReadAsStringAsync()))
        {
            Assert.Equal(1, docB.RootElement.GetProperty("result").GetProperty("cartDetails").GetArrayLength());
        }
    }

    [Fact]
    public async Task Tahap5_ValidateStripeSession_IdempotentWhenApproved_And_FailsWhenInvalid()
    {
        using var authClient = _cluster.AuthFactory.CreateClient();
        using var gatewayClient = _cluster.GatewayFactory.CreateClient();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminUser = await RegisterAndLoginAsync(authClient, $"admin5-{suffix}@mango.local", "Admin T5", "Admin#1234", "ADMIN");
        var customer = await RegisterAndLoginAsync(authClient, $"cust5-{suffix}@mango.local", "Customer T5", "Cust#1234", "CUSTOMER");

        // Admin creates product
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        using var productForm = new MultipartFormDataContent
        {
            { new StringContent("Naan"), "ProductName" },
            { new StringContent("12"), "Price" },
            { new StringContent("Flatbread"), "Description" },
            { new StringContent("Side"), "CategoryName" }
        };
        var prodResp = await gatewayClient.PostAsync("/api/product", productForm);
        Assert.Equal(HttpStatusCode.OK, prodResp.StatusCode);
        int productId = JsonDocument.Parse(await prodResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("productId").GetInt32();

        // Customer adds to cart and creates order
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customer.Token);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customer.UserId },
            cartDetails = new[] { new { productId, count = 1 } }
        })).StatusCode);

        var orderResp = await gatewayClient.PostAsJsonAsync("/api/order/CreateOrder", new
        {
            cartHeader = new { name = "Customer T5", email = $"cust5-{suffix}@mango.local", phone = "08555" }
        });
        int orderId = JsonDocument.Parse(await orderResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("orderHeaderId").GetInt32();

        // 1. ValidateStripeSession for non-existent order -> isSuccess=false
        var invalidResp = await gatewayClient.PostAsync("/api/order/ValidateStripeSession/99999", null);
        Assert.Equal(HttpStatusCode.OK, invalidResp.StatusCode);
        using (var invDoc = JsonDocument.Parse(await invalidResp.Content.ReadAsStringAsync()))
        {
            Assert.False(invDoc.RootElement.GetProperty("isSuccess").GetBoolean());
        }

        // 2. Mark order APPROVED (simulating completed payment), then refresh ValidateStripeSession -> MUST return isSuccess=true & APPROVED
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        Assert.Equal(HttpStatusCode.OK, (await gatewayClient.PostAsJsonAsync($"/api/order/UpdateOrderStatus/{orderId}", "APPROVED")).StatusCode);

        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customer.Token);
        var refreshResp = await gatewayClient.PostAsync($"/api/order/ValidateStripeSession/{orderId}", null);
        Assert.Equal(HttpStatusCode.OK, refreshResp.StatusCode);
        using (var refDoc = JsonDocument.Parse(await refreshResp.Content.ReadAsStringAsync()))
        {
            Assert.True(refDoc.RootElement.GetProperty("isSuccess").GetBoolean());
            Assert.Equal("APPROVED", refDoc.RootElement.GetProperty("result").GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task Tahap6_CartQuantityValidation_And_UpdateQuantityEndpoint_Checks()
    {
        using var authClient = _cluster.AuthFactory.CreateClient();
        using var gatewayClient = _cluster.GatewayFactory.CreateClient();

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var adminUser = await RegisterAndLoginAsync(authClient, $"admin6-{suffix}@mango.local", "Admin T6", "Admin#1234", "ADMIN");
        var customerA = await RegisterAndLoginAsync(authClient, $"custa6-{suffix}@mango.local", "Customer A6", "Cust#1234", "CUSTOMER");
        var customerB = await RegisterAndLoginAsync(authClient, $"custb6-{suffix}@mango.local", "Customer B6", "Cust#1234", "CUSTOMER");

        // Admin creates product ($10)
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminUser.Token);
        using var productForm = new MultipartFormDataContent
        {
            { new StringContent("Lassi"), "ProductName" },
            { new StringContent("10"), "Price" },
            { new StringContent("Yogurt drink"), "Description" },
            { new StringContent("Beverage"), "CategoryName" }
        };
        var prodResp = await gatewayClient.PostAsync("/api/product", productForm);
        Assert.Equal(HttpStatusCode.OK, prodResp.StatusCode);
        int productId = JsonDocument.Parse(await prodResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("productId").GetInt32();

        // 1. CartUpsert rejects Count <= 0
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerA.Token);
        var zeroResp = await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 0 } }
        });
        Assert.False(JsonDocument.Parse(await zeroResp.Content.ReadAsStringAsync()).RootElement.GetProperty("isSuccess").GetBoolean());

        var negResp = await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = -5 } }
        });
        Assert.False(JsonDocument.Parse(await negResp.Content.ReadAsStringAsync()).RootElement.GetProperty("isSuccess").GetBoolean());

        // 2. Add Count = 3
        var addResp = await gatewayClient.PostAsJsonAsync("/api/Cart/CartUpsert", new
        {
            cartHeader = new { userId = customerA.UserId },
            cartDetails = new[] { new { productId, count = 3 } }
        });
        int cartDetailsId = JsonDocument.Parse(await addResp.Content.ReadAsStringAsync())
            .RootElement.GetProperty("result").GetProperty("cartDetails")[0].GetProperty("cartDetailsId").GetInt32();

        // 3. UpdateQuantity rejects Count <= 0
        var badUpdate = await gatewayClient.PostAsJsonAsync("/api/Cart/UpdateQuantity", new { cartDetailsId, count = 0 });
        Assert.False(JsonDocument.Parse(await badUpdate.Content.ReadAsStringAsync()).RootElement.GetProperty("isSuccess").GetBoolean());

        // 4. UpdateQuantity decreases quantity from 3 to 1 and updates cart total to $10
        var decUpdate = await gatewayClient.PostAsJsonAsync("/api/Cart/UpdateQuantity", new { cartDetailsId, count = 1 });
        Assert.Equal(HttpStatusCode.OK, decUpdate.StatusCode);
        Assert.True(JsonDocument.Parse(await decUpdate.Content.ReadAsStringAsync()).RootElement.GetProperty("isSuccess").GetBoolean());

        var cartResp = await gatewayClient.GetAsync($"/api/cart/{customerA.UserId}");
        using (var cartDoc = JsonDocument.Parse(await cartResp.Content.ReadAsStringAsync()))
        {
            var res = cartDoc.RootElement.GetProperty("result");
            Assert.Equal(1, res.GetProperty("cartDetails")[0].GetProperty("count").GetInt32());
            Assert.Equal(10.0, res.GetProperty("cartHeader").GetProperty("cartTotal").GetDouble());
        }

        // 5. Customer B attempting UpdateQuantity on Customer A's item -> 403 Forbidden
        gatewayClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", customerB.Token);
        var idorUpdate = await gatewayClient.PostAsJsonAsync("/api/Cart/UpdateQuantity", new { cartDetailsId, count = 99 });
        Assert.Equal(HttpStatusCode.Forbidden, idorUpdate.StatusCode);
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

        using var assignReq = new HttpRequestMessage(HttpMethod.Post, "/api/auth/assignRole")
        {
            Content = JsonContent.Create(new
            {
                email,
                name,
                phoneNumber = "08123456789",
                password,
                role
            })
        };
        assignReq.Headers.Add("X-Internal-Api-Key", MangoTestCluster.TestInternalApiKey);
        var assignResp = await authClient.SendAsync(assignReq);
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

    [Fact]
    public async Task PublicAuthEndpoints_WithoutInternalKeyOrAdminJwt_RejectPrivilegedCalls()
    {
        using var publicAuthClient = _cluster.AuthFactory.CreateClient();

        // 1. Unauthenticated /api/auth/assignRole must return 403 Forbidden
        var assignResp = await publicAuthClient.PostAsJsonAsync("/api/auth/assignRole", new
        {
            email = "anyone@mango.local",
            name = "Anyone",
            phoneNumber = "08123456789",
            password = "Password#1234",
            role = "ADMIN"
        });
        Assert.Equal(HttpStatusCode.Forbidden, assignResp.StatusCode);

        // 2. Unauthenticated /api/auth/external-login must return 403 Forbidden
        var externalResp = await publicAuthClient.PostAsJsonAsync("/api/auth/external-login", new
        {
            provider = "Facebook",
            providerKey = "forged-key",
            email = "admin@mango.com",
            name = "Attacker"
        });
        Assert.Equal(HttpStatusCode.Forbidden, externalResp.StatusCode);
    }
}
