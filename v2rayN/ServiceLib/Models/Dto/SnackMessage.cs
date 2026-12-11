namespace ServiceLib.Models.Dto;

/// <summary>
/// Payload of <see cref="ServiceLib.Events.AppEvents.SendSnackMsgRequested"/>.
/// The implicit conversion from <see cref="string"/> keeps existing
/// <c>Publish("text")</c> call sites compiling; they are sent as <see cref="ENoticeSeverity.Info"/>.
/// </summary>
public sealed record SnackMessage(string Content, ENoticeSeverity Severity = ENoticeSeverity.Info)
{
    public static implicit operator SnackMessage(string content) => new(content);

    public override string ToString() => Content;
}
