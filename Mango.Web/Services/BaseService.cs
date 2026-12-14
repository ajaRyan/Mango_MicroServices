using Mango.Web.Models;
using Mango.Web.Services.IServices;
using Mango.Web.Utility;
using Newtonsoft.Json;
using System.Net;
using System.Net.Http.Headers;
using System.Text;


namespace Mango.Web.Services
{
    /// <summary>
    /// Provides a base HTTP service that sends requests to downstream APIs using an <see cref="IHttpClientFactory"/>.
    /// Centralizes request construction, dispatch, and response handling into a consistent <see cref="ResponsesDto"/>.
    /// </summary>
    public class BaseService : IBaseService
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ITokenProvider _tokenProvider;
        private readonly IConfiguration _configuration;
        /// <summary>
        /// Initializes a new instance of the <see cref="BaseService"/> class.
        /// </summary>
        /// <param name="httpClientFactory">Factory used to create named <see cref="HttpClient"/> instances.</param>
        public BaseService(IHttpClientFactory httpClientFactory, ITokenProvider tokenProvider, IConfiguration configuration)
        {
            _httpClientFactory = httpClientFactory;
            _tokenProvider = tokenProvider;
            _configuration = configuration;
        }

        /// <summary>
        /// Sends an HTTP request based on the provided <see cref="RequestDto"/> and returns a standardized <see cref="ResponsesDto"/>.
        /// </summary>
        /// <param name="requestDto">Request payload containing URL, HTTP method, and optional body.</param>
        /// <returns>A task producing a <see cref="ResponsesDto"/> with success flag, message, and data as provided by the API.</returns>
        public async Task<ResponsesDto?> SendAsync(RequestDto requestDto, bool withBearer = true)
        {
            try
            {
                //Membuat instance HttpClient menggunakan factory
                HttpClient client = _httpClientFactory.CreateClient("MangoAPI");

                //Membuat instance HttpRequestMessage dan Set header Accept ke application/json
                HttpRequestMessage message = new HttpRequestMessage();
                if (requestDto.ContentType == SD.ContentType.MultipartFormData)
                {
                    message.Headers.Add("Accept", "*/*");
                }
                else
                {
                    message.Headers.Add("Accept", "application/json");
                }

                // NOTE: Add auth header here if token/authorization is required, e.g.:
                // message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
                if (withBearer)
                {
                    var token = _tokenProvider.GetToken();
                    if (!string.IsNullOrWhiteSpace(token))
                    {
                        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                    }
                }
                if (requestDto.ContentType == SD.ContentType.MultipartFormData && requestDto.Data != null)
                {
                    var content = new MultipartFormDataContent();
                    foreach (var prop in requestDto.Data.GetType().GetProperties())
                    {
                        var propValue = prop.GetValue(requestDto.Data);
                        if (propValue is IFormFile formFile)
                        {
                            var fileContent = new StreamContent(formFile.OpenReadStream());
                            content.Add(fileContent, prop.Name, formFile.FileName);
                        }
                        else if (propValue != null)
                        {
                            content.Add(new StringContent(propValue.ToString() ?? string.Empty), prop.Name);
                        }
                    }
                    message.Content = content;
                }
                else
                {
                    // Kalau Request memiliki data Body berarti Post/Put/Delete
                    if (requestDto.Data != null)
                    {
                        //Lakukan serialisasi data ke JSON dan masukkan ke content request
                        message.Content = new StringContent(JsonConvert.SerializeObject(requestDto.Data), Encoding.UTF8, "application/json");

                    }
                }


                    // Mengisi Target Url kemana request akan dikirim
                    message.RequestUri = new Uri(requestDto.Url);

                // Attach internal service key only for server-to-server AuthApi calls
                var internalApiKey = _configuration["InternalApi:Key"];
                if (!string.IsNullOrWhiteSpace(internalApiKey) &&
                    !string.IsNullOrWhiteSpace(SD.AuthApiBase) &&
                    requestDto.Url.StartsWith(SD.AuthApiBase, StringComparison.OrdinalIgnoreCase))
                {
                    message.Headers.Add("X-Internal-Api-Key", internalApiKey);
                }

              

                // Membuat Response Message, Response ini akan menampung response dari API Server
                HttpResponseMessage? ApiResponse = null;

                // Tentukan HTTP Method yang akan digunakan berdasarkan ApiType di RequestDto
                switch (requestDto.ApiType)
                {
                    case SD.ApiType.POST:
                        message.Method = HttpMethod.Post;
                        break;
                    case SD.ApiType.PUT:
                        message.Method = HttpMethod.Put;
                        break;
                    case SD.ApiType.DELETE:
                        message.Method = HttpMethod.Delete;
                        break;
                    default:
                        message.Method = HttpMethod.Get;
                        break;
                }

                // Melakukan Task Async mengirim request ke API Server dan menunggu responsenya
                //Client .SendAsync mengirim request HttpRequestMessage dan Await sambil melakukan proses lain
                // Setelah response diterima, response disimpan di ApiResponse
                //SendAsync Task mengirim request HttpRequestMessage dan mengembalikan HttpResponseMessage
                //SendAsync digunakan karna fleksible bisa mengirim berbagai jenis request (GET, POST, PUT, DELETE)
                ApiResponse = await client.SendAsync(message);

                // Api Response Berisikan StatusCode dan Content
                //Cek StatusCode dari ApiResponse untuk menentukan tindakan selanjutnya
                switch (ApiResponse.StatusCode)
                {
                    case HttpStatusCode.NotFound:
                        return new ResponsesDto() { IsSuccess = false, Message = "not found", StatusCode = HttpStatusCode.NotFound };
                    case HttpStatusCode.Forbidden:
                        return new ResponsesDto() { IsSuccess = false, Message = "Access Denied", StatusCode = HttpStatusCode.Forbidden };
                    case HttpStatusCode.Unauthorized:
                        return new ResponsesDto() { IsSuccess = false, Message = "Unauthorized", StatusCode = HttpStatusCode.Unauthorized };
                    case HttpStatusCode.InternalServerError:
                        return new ResponsesDto() { IsSuccess = false, Message = "Internal Server Error", StatusCode = HttpStatusCode.InternalServerError };
                    default:
                        var apiContent = await ApiResponse.Content.ReadAsStringAsync();
                        var ApiResponseDto = JsonConvert.DeserializeObject<ResponsesDto>(apiContent)
                            ?? new ResponsesDto { IsSuccess = false, Message = "Empty or invalid API response." };
                        ApiResponseDto.StatusCode = ApiResponse.StatusCode;
                        return ApiResponseDto;
                }

            }
            catch (Exception ex)
            {
                // On unexpected exceptions, translate to a failed response with the error message.
                var dto = new ResponsesDto
                {
                    IsSuccess = false,
                    Message = ex.Message.ToString()
                };
                return dto;

            }
        }
    }
}
