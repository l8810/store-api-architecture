using Confluent.Kafka;

namespace StoreApi.Services;

public class KafkaConsumerHostedService : BackgroundService
{
    private readonly string _bootstrapServers;
    private readonly string _topic;
    private readonly ILogger<KafkaConsumerHostedService> _logger;

    public KafkaConsumerHostedService(IConfiguration configuration, ILogger<KafkaConsumerHostedService> logger)
    {
        _logger = logger;

        var section = configuration.GetSection("KafkaSettings");

        _bootstrapServers = section["BootstrapServers"]
            ?? throw new InvalidOperationException("KafkaSettings:BootstrapServers is not configured");

        _topic = section["TransactionTopic"]
            ?? throw new InvalidOperationException("KafkaSettings:TransactionTopic is not configured");
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Task.Run moves the blocking Consume loop off the startup thread
        // so the host can finish initializing other services.
        return Task.Run(() => RunConsumerLoop(stoppingToken), stoppingToken);
    }

    private void RunConsumerLoop(CancellationToken stoppingToken)
    {
        var config = new ConsumerConfig
        {
            BootstrapServers = _bootstrapServers,
            GroupId = "store-analytics-group",
            AutoOffsetReset = AutoOffsetReset.Earliest
        };

        using var consumer = new ConsumerBuilder<string, string>(config).Build();

        consumer.Subscribe(_topic);
        _logger.LogInformation("Kafka consumer subscribed to topic '{Topic}'", _topic);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var result = consumer.Consume(stoppingToken);

                _logger.LogInformation(
                    "Kafka message received — Key: {Key} | Value: {Value}",
                    result.Message.Key,
                    result.Message.Value
                );
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on graceful shutdown — no action needed.
            _logger.LogInformation("Kafka consumer shutting down gracefully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unexpected error in Kafka consumer loop");
        }
        finally
        {
            consumer.Close();
            _logger.LogInformation("Kafka consumer closed");
        }
    }
}
