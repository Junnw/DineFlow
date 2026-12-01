namespace DineFlow.Checkout;

public static class CustomerLanguage
{
    public const string CookieName = "__Host-DineFlowLanguage";

    public static string? Read(HttpRequest request)
    {
        return request.Cookies.TryGetValue(CookieName, out var value) && IsSupported(value)
            ? value
            : null;
    }

    public static bool IsSupported(string? value) => value is "en" or "ms" or "zh-Hans";

    public static string Portion(string portion, string language) => (portion, language) switch
    {
        ("1 box of 6 egg tarts", "ms") => "1 kotak berisi 6 tart telur",
        ("1 box of 6 egg tarts", "zh-Hans") => "1盒6个蛋挞",
        ("1 pack of 2 egg tarts", "ms") => "1 pek berisi 2 tart telur",
        ("1 pack of 2 egg tarts", "zh-Hans") => "1包2个蛋挞",
        ("1 bun", "ms") => "1 roti bun",
        ("1 bun", "zh-Hans") => "1个面包",
        ("1 individual main serving", "ms") => "1 hidangan utama untuk seorang",
        ("1 individual main serving", "zh-Hans") => "1份单人主食",
        ("1 sandwich (2 slices)", "ms") => "1 sandwic (2 keping roti)",
        ("1 sandwich (2 slices)", "zh-Hans") => "1份三明治（2片面包）",
        ("1 serving of toast with chicken curry", "ms") => "1 hidangan roti bakar dengan kari ayam",
        ("1 serving of toast with chicken curry", "zh-Hans") => "1份鸡肉咖喱吐司",
        ("1 serving of 2 eggs", "ms") => "1 hidangan 2 biji telur",
        ("1 serving of 2 eggs", "zh-Hans") => "1份2个鸡蛋",
        ("1 serving of 5 fish balls", "ms") => "1 hidangan 5 biji bebola ikan",
        ("1 serving of 5 fish balls", "zh-Hans") => "1份5颗鱼丸",
        ("1 side serving", "ms") => "1 hidangan sampingan",
        ("1 side serving", "zh-Hans") => "1份配菜",
        ("1 dessert cup", "ms") => "1 cawan pencuci mulut",
        ("1 dessert cup", "zh-Hans") => "1杯甜品",
        ("1 bowl", "ms") => "1 mangkuk",
        ("1 bowl", "zh-Hans") => "1碗",
        ("1 regular cup (250 mL)", "ms") => "1 cawan biasa (250 mL)",
        ("1 regular cup (250 mL)", "zh-Hans") => "1杯普通份量（250毫升）",
        _ => portion
    };
}
