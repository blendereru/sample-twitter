using System.Text.Json;
using System.Threading.Channels;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using SampleTwitter.API.DTOs.ResponseDTOs;

namespace SampleTwitter.API.IntegrationTests.Infrastructure;

public sealed class NotificationHubClient : IAsyncDisposable
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HubConnection _connection;
    private readonly Channel<NotificationResponse> _received = Channel.CreateUnbounded<NotificationResponse>();
    private readonly Channel<JsonElement> _rawReceived = Channel.CreateUnbounded<JsonElement>();
    private readonly Channel<NotificationRemovedDto> _removed = Channel.CreateUnbounded<NotificationRemovedDto>();
    private readonly Channel<NotificationsReadDto> _read = Channel.CreateUnbounded<NotificationsReadDto>();

    private NotificationHubClient(HubConnection connection)
    {
        _connection = connection;

        _connection.On<JsonElement>("NotificationReceived", raw =>
        {
            var cloned = raw.Clone();
            _rawReceived.Writer.TryWrite(cloned);

            var notification = cloned.Deserialize<NotificationResponse>(WebJsonOptions);
            if (notification is not null)
            {
                _received.Writer.TryWrite(notification);
            }
        });

        _connection.On<NotificationRemovedDto>("NotificationRemoved", removed =>
            _removed.Writer.TryWrite(removed));

        _connection.On<NotificationsReadDto>("NotificationsRead", read =>
            _read.Writer.TryWrite(read));
    }

    public static HubConnection BuildConnection(ApiWebApplicationFactory factory, string? cookie)
    {
        return new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, "/hubs/notifications"), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
                if (cookie is not null)
                {
                    o.Headers["Cookie"] = cookie;
                }
            })
            .Build();
    }

    public static async Task<NotificationHubClient> ConnectAsync(ApiWebApplicationFactory factory, string cookie)
    {
        var connection = BuildConnection(factory, cookie);
        var client = new NotificationHubClient(connection);
        await connection.StartAsync();
        return client;
    }

    public Task<NotificationResponse> WaitForNotificationAsync(TimeSpan? timeout = null)
        => ReadWithTimeoutAsync(_received.Reader, "NotificationReceived", timeout ?? DefaultTimeout);

    public Task<JsonElement> WaitForRawNotificationAsync(TimeSpan? timeout = null)
        => ReadWithTimeoutAsync(_rawReceived.Reader, "NotificationReceived (raw)", timeout ?? DefaultTimeout);

    public Task<NotificationRemovedDto> WaitForRemovedAsync(TimeSpan? timeout = null)
        => ReadWithTimeoutAsync(_removed.Reader, "NotificationRemoved", timeout ?? DefaultTimeout);

    public Task<NotificationsReadDto> WaitForReadAsync(TimeSpan? timeout = null)
        => ReadWithTimeoutAsync(_read.Reader, "NotificationsRead", timeout ?? DefaultTimeout);

    private static async Task<T> ReadWithTimeoutAsync<T>(ChannelReader<T> reader, string eventName, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        try
        {
            return await reader.ReadAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"Timed out after {timeout.TotalSeconds:F1}s waiting for SignalR event '{eventName}'.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }
}