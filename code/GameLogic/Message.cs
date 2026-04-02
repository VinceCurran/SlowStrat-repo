using System;

namespace SlackStrategyGame.GameLogic;

public class Message
{
    public string Id { get; } = Guid.NewGuid().ToString();
    public string SenderId { get; }
    public string RecipientId { get; }
    public string Content { get; }
    public DateTime SentAt { get; }

    public Message(string senderId, string recipientId, string content, DateTime sentAt)
    {
        SenderId = senderId;
        RecipientId = recipientId;
        Content = content;
        SentAt = sentAt;
    }
}
