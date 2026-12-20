using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SampleTwitter.API.Hubs;

[Authorize]
public class NotificationHub : Hub<INotificationClient>
{
}