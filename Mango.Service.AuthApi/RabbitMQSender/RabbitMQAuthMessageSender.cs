
using RabbitMQ.Client;
using System.ComponentModel.Design;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Mango.Service.AuthApi.RabbitMQSender
{
    public class RabbitMQAuthMessageSender : IRabbitMQAuthMessageSender
    {
        private readonly string _hostName;
        private readonly string _userName;
        private readonly string _password;
        private IConnection _Connection;

        public RabbitMQAuthMessageSender()
        {
            _hostName = "localhost";
            _userName = "guest";
            _password = "guest";
        }
        public async Task SendAuthMessage(object message, string queueName)
        {
            var factory = new ConnectionFactory()
            {
                HostName = _hostName,
                UserName = _userName,
                Password = _password
            };
            _Connection = await  factory.CreateConnectionAsync();

            using (var channel = await _Connection.CreateChannelAsync())
            {
                await channel.QueueDeclareAsync(queueName,false,false,false,null);
                var jsonMessage = JsonSerializer.Serialize(message);
                var body = Encoding.UTF8.GetBytes(jsonMessage);
                await channel.BasicPublishAsync(exchange: "", routingKey: queueName ,body: body);
            }

        }

   
    }
}
