using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using System.Security.Claims;

namespace student_room_finder_api.Hubs
{
    [Authorize]
    public class ChatHub : Hub
    {
        private readonly ILogger<ChatHub> _logger;

        public ChatHub(ILogger<ChatHub> logger)
        {
            _logger = logger;
        }

        /// <summary>
        /// Called when client connects to SignalR hub
        /// </summary>
        public override async Task OnConnectedAsync()
        {
            var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var userName = Context.User?.FindFirst(ClaimTypes.Name)?.Value ?? "Unknown";
            
            _logger.LogInformation("User {UserId} ({UserName}) connected to ChatHub. ConnectionId: {ConnectionId}", 
                userId, userName, Context.ConnectionId);

            await base.OnConnectedAsync();
        }

        /// <summary>
        /// Called when client disconnects from SignalR hub
        /// </summary>
        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            
            if (exception != null)
            {
                _logger.LogError(exception, "User {UserId} disconnected with error. ConnectionId: {ConnectionId}", 
                    userId, Context.ConnectionId);
            }
            else
            {
                _logger.LogInformation("User {UserId} disconnected. ConnectionId: {ConnectionId}", 
                    userId, Context.ConnectionId);
            }

            await base.OnDisconnectedAsync(exception);
        }

        /// <summary>
        /// Join a conversation group (called when user opens a conversation)
        /// </summary>
        public async Task JoinConversation(string conversationId)
        {
            var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            
            await Groups.AddToGroupAsync(Context.ConnectionId, $"conversation_{conversationId}");
            
            _logger.LogInformation("User {UserId} joined conversation {ConversationId}. ConnectionId: {ConnectionId}", 
                userId, conversationId, Context.ConnectionId);
        }

        /// <summary>
        /// Leave a conversation group (called when user closes a conversation)
        /// </summary>
        public async Task LeaveConversation(string conversationId)
        {
            var userId = Context.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, $"conversation_{conversationId}");
            
            _logger.LogInformation("User {UserId} left conversation {ConversationId}. ConnectionId: {ConnectionId}", 
                userId, conversationId, Context.ConnectionId);
        }

        /// <summary>
        /// Send "user is typing" indicator
        /// </summary>
        public async Task SendTypingIndicator(string conversationId, string userName)
        {
            await Clients.OthersInGroup($"conversation_{conversationId}")
                .SendAsync("UserTyping", new { conversationId, userName });
        }
    }
}

