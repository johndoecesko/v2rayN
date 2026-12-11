namespace ServiceLib.Manager;

public class NoticeManager
{
    private static readonly Lazy<NoticeManager> _instance = new(() => new());
    public static NoticeManager Instance => _instance.Value;

    /// <summary>
    /// Shows a toast. The severity is inferred for the generic success/failure messages
    /// (<see cref="ResUI.OperationSuccess"/>, <see cref="ResUI.OperationFailed"/>); everything else is informational.
    /// </summary>
    public void Enqueue(string? content)
    {
        Enqueue(content, InferSeverity(content));
    }

    public void Enqueue(string? content, ENoticeSeverity severity)
    {
        if (content.IsNullOrEmpty())
        {
            return;
        }
        AppEvents.SendSnackMsgRequested.Publish(new SnackMessage(content, severity));
    }

    public void EnqueueSuccess(string? content) => Enqueue(content, ENoticeSeverity.Success);

    public void EnqueueWarning(string? content) => Enqueue(content, ENoticeSeverity.Warning);

    public void EnqueueError(string? content) => Enqueue(content, ENoticeSeverity.Error);

    private static ENoticeSeverity InferSeverity(string? content)
    {
        if (content == ResUI.OperationSuccess)
        {
            return ENoticeSeverity.Success;
        }
        if (content == ResUI.OperationFailed)
        {
            return ENoticeSeverity.Error;
        }
        return ENoticeSeverity.Info;
    }

    public void SendMessage(string? content)
    {
        if (content.IsNullOrEmpty())
        {
            return;
        }
        AppEvents.SendMsgViewRequested.Publish(content);
    }

    public void SendMessageEx(string? content)
    {
        if (content.IsNullOrEmpty())
        {
            return;
        }
        content = $"{DateTime.Now:yyyy/MM/dd HH:mm:ss} {content}";
        SendMessage(content);
    }

    public void SendMessageAndEnqueue(string? msg)
    {
        Enqueue(msg);
        SendMessage(msg);
    }

    /// <summary>
    /// Sends each error and warning in <paramref name="validatorResult"/> to the message panel
    /// and enqueues a summary snack notification (capped at 10 messages).
    /// Returns <c>true</c> when there were any messages so the caller can decide on early-return
    /// based on <see cref="NodeValidatorResult.Success"/>.
    /// </summary>
    public bool NotifyValidatorResult(NodeValidatorResult validatorResult)
    {
        var msgs = new List<string>([.. validatorResult.Errors, .. validatorResult.Warnings]);
        if (msgs.Count == 0)
        {
            return false;
        }
        foreach (var msg in msgs)
        {
            SendMessage(msg);
        }
        Enqueue(Utils.List2String(msgs.Take(10).ToList(), true));
        return true;
    }
}
