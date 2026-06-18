namespace StoreApi.Services;

public interface IKafkaProducerService
{
    Task PublishTransactionAsync(string key, string message);
}
