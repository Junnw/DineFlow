namespace DineFlow.Checkout;

public sealed record CustomerMenuText(
    string Menu, string Language, string Quantity, string UpdateBasket,
    string ReviewOrder, string RemoveUnavailable, string ReviewHeading,
    string Total, string RecoveryInstruction, string PlaceOrder,
    string Order, string Status, string AwaitingPayment, string StartAnother,
    string RetryHeading, string RetryInstruction, string RetryOrder,
    string Received, string Accepted)
{
    public static CustomerMenuText For(string language) => language switch
    {
        "ms" => new("Menu bungkus", "Bahasa", "Kuantiti (0 untuk buang)", "Kemas kini bakul",
            "Semak pesanan", "Buang item yang tiada", "Semak pesanan bungkus",
            "Jumlah", "Simpan kod pemulihan peribadi ini untuk bantuan di cawangan pengambilan:", "Buat pesanan",
            "Pesanan", "Status", "Menunggu pembayaran", "Mulakan pesanan bungkus lain",
            "Pengesahan pesanan tertunda", "Semak cubaan ini sekali lagi atau minta bantuan kakitangan cawangan dengan kod pemulihan peribadi anda.", "Cuba semula pesanan",
            "Diterima", "Diterima untuk diproses"),
        "zh-Hans" => new("外带菜单", "语言", "数量（0为移除）", "更新购物篮",
            "确认订单", "移除不可供应的商品", "确认外带订单",
            "总额", "请保管此私人恢复码，以便在取餐分店寻求协助：", "提交订单",
            "订单", "状态", "等待付款", "开始另一笔外带订单",
            "订单确认待处理", "请再次查看此订单，或凭私人恢复码向分店员工寻求协助。", "重试下单",
            "已收到", "已接单"),
        _ => new("Takeaway menu", "Language", "Quantity (0 removes)", "Update basket",
            "Review takeaway order", "Remove unavailable item", "Review takeaway order",
            "Total", "Keep this private recovery code for help at the collection branch:", "Place order",
            "Order", "Status", "Awaiting payment", "Start another takeaway order",
            "Order confirmation pending", "Check this attempt again or ask branch staff to check your private recovery code.", "Retry this checkout",
            "Received", "Accepted")
    };
}
