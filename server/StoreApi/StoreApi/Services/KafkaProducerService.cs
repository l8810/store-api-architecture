using Confluent.Kafka;

namespace StoreApi.Services;

public class KafkaProducerService : IKafkaProducerService, IDisposable
{
    private readonly IProducer<string, string> _producer;
    private readonly string _topic;
    private readonly ILogger<KafkaProducerService> _logger;

    public KafkaProducerService(IConfiguration configuration, ILogger<KafkaProducerService> logger)
    {
        _logger = logger;

        var section = configuration.GetSection("KafkaSettings");

        var bootstrapServers = section["BootstrapServers"]
            ?? throw new InvalidOperationException("KafkaSettings:BootstrapServers is not configured");

        _topic = section["TransactionTopic"]
            ?? throw new InvalidOperationException("KafkaSettings:TransactionTopic is not configured");

        _producer = new ProducerBuilder<string, string>(
            new ProducerConfig { BootstrapServers = bootstrapServers }
        ).Build();
    }

    public async Task PublishTransactionAsync(string key, string message)
    {
        var result = await _producer.ProduceAsync(
            _topic,
            new Message<string, string> { Key = key, Value = message }
        );

        _logger.LogInformation(
            "Kafka message delivered → topic={Topic} partition={Partition} offset={Offset}",
            result.Topic, result.Partition.Value, result.Offset.Value
        );
    }

    public void Dispose()
    {
        _producer.Flush(TimeSpan.FromSeconds(10));
        _producer.Dispose();
    }
}
