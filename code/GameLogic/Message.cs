using System;
using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

public class Message
{
    public string Id { get; }
    public string SenderId { get; }
    public string RecipientId { get; }
    public string Content { get; }
    public DateTime SentAt { get; }

    // What the sender saw, when this is a report from the field. Null for orders and letters.
    public IReadOnlyList<Sighting>? Report { get; }

    public Message(string senderId, string recipientId, string content, DateTime sentAt, string? id = null,
        IReadOnlyList<Sighting>? report = null)
    {
        Id = id ?? Guid.NewGuid().ToString();
        SenderId = senderId;
        RecipientId = recipientId;
        Content = content;
        SentAt = sentAt;
        Report = report;
    }
}
