namespace DineFlow.Models;

public static class OrderStatus
{
    public const string AwaitingPayment = "AwaitingPayment";
    public const string Received = "Received";
    public const string Accepted = "Accepted";
    public const string Ready = "Ready";
    public const string HandedOff = "HandedOff";

    internal const string SqlConstraint =
        $"[Status] IN (N'{AwaitingPayment}', N'{Received}', N'{Accepted}', N'{Ready}', N'{HandedOff}')";
}
