using System;
using System.Collections.Generic;

namespace SlackStrategyGame.GameLogic;

// Why a message was written, so the characters who get it know what to make of it. The player only sees the words.
public enum Purpose
{
    None,     // orders and reports
    Letter,   // a ruler's own words
    Reply,
    Friendly, // one character to another
    Grumble,  // the same, by someone unhappy with their king
    Plea,
    Thanks,
    Plot,     // will you join us against the king?
    Pledge,
    Refusal,
    Demand,   // rule, or be replaced
    Warning,  // someone is plotting
    Tipoff    // the king has been asking about you
}

public class Message
{
    public string Id { get; }
    public string SenderId { get; }
    public string RecipientId { get; }
    public string Content { get; }
    public DateTime SentAt { get; }

    // What the sender saw, when this is a report from the field. Null for orders and letters.
    public IReadOnlyList<Sighting>? Report { get; }

    // Set on a spy's copy of someone else's message: every faction whose spies have copied it along the
    // way. None of them does so twice, or two spies could copy each other for ever.
    public IReadOnlyList<string> Lineage { get; }

    public Purpose Purpose { get; }

    // Ounces of silver in the messenger's bag.
    public double Silver { get; }

    public Message(string senderId, string recipientId, string content, DateTime sentAt, string? id = null,
        IReadOnlyList<Sighting>? report = null, IReadOnlyList<string>? lineage = null,
        Purpose purpose = Purpose.None, double silver = 0)
    {
        Id = id ?? Guid.NewGuid().ToString();
        SenderId = senderId;
        RecipientId = recipientId;
        Content = content;
        SentAt = sentAt;
        Report = report;
        Lineage = lineage ?? [];
        Purpose = purpose;
        Silver = silver;
    }
}
