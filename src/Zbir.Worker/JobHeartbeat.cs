namespace Zbir.Worker;

public sealed class JobHeartbeat(IConfiguration configuration, ILogger<JobHeartbeat> logger)
{
    private readonly string? _directory = configuration["Heartbeat:Directory"];

    public void Beat(string job)
    {
        if (string.IsNullOrWhiteSpace(_directory))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(_directory);
            File.WriteAllText(Path.Combine(_directory, job), string.Empty);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("The heartbeat of {Job} is not saved: {Reason}", job, exception.Message);
        }
    }
}
