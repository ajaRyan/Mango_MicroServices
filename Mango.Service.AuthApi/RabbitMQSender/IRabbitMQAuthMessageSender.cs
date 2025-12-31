namespace Mango.Service.AuthApi.RabbitMQSender
{
    public interface IRabbitMQAuthMessageSender
    {
        public  Task SendAuthMessage(object message, string queueName);
    }
}
