using System;
using QQCPA.Models;

namespace QQCPA.Controls.Finance;

public sealed class ReceiveableRow
{
    public ContractReceiveable Source { get; init; } = new();
    public string ReceiveableNumber => Source.ReceiveableNumber ?? "";
    public string Title => Source.Title ?? "";
    public string ProjectDisplay { get; init; } = "";
    public decimal? Amount => Source.Amount;
    public DateTime? BeginTime => Source.BeginTime;
    public DateTime? EndTime => Source.EndTime;
    public string ReceiveableTypeDisplay { get; init; } = "";
    public string Description => Source.Description ?? "";
}

public sealed class PayableRow
{
    public ContractPayable Source { get; init; } = new();
    public string PayableNumber => Source.PayableNumber ?? "";
    public string Title => Source.Title ?? "";
    public string ProjectDisplay { get; init; } = "";
    public decimal? Amount => Source.Amount;
    public string AccountPayableTypeDisplay { get; init; } = "";
    public string AccountPayableWayDisplay { get; init; } = "";
    public string Description => Source.Description ?? "";
}
