using DineFlow.Models;

namespace DineFlow.Payments;

public sealed record ReceiptText(string Receipt, string Branch, string Item, string Quantity, string UnitPrice,
    string Subtotal, string Total, string Paid, string Reference, string Confirmed, string Cash, string Card, string Gateway)
{
    public string Method(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => Cash,
        PaymentMethod.CardSimulation => Card,
        _ => Gateway
    };

    public static ReceiptText For(string? language) => language switch
    {
        "ms" => new("Resit", "Cawangan", "Item", "Kuantiti", "Harga unit", "Subjumlah", "Jumlah", "Dibayar",
            "Rujukan", "Disahkan", "Tunai", "Simulasi kad", "Simulasi gerbang pembayaran"),
        "zh-Hans" => new("收据", "分店", "商品", "数量", "单价", "小计", "总计", "已支付", "支付编号", "确认时间",
            "现金", "模拟银行卡", "模拟支付网关"),
        _ => new("Receipt", "Branch", "Item", "Quantity", "Unit price", "Subtotal", "Total", "Paid", "Reference",
            "Confirmed", "Cash", "Card simulation", "Gateway simulation")
    };
}
