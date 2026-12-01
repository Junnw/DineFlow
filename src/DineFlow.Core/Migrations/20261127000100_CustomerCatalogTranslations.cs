using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DineFlow.Migrations;

public partial class CustomerCatalogTranslations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // The legacy seed did not record which English values were placeholders.
        // Only empty fields are safe to fill without explicit catalog review.
        migrationBuilder.Sql("""
            UPDATE p SET
                NameMs = CASE WHEN LTRIM(RTRIM(p.NameMs)) = N'' THEN v.NameMs ELSE p.NameMs END,
                NameZhHans = CASE WHEN LTRIM(RTRIM(p.NameZhHans)) = N'' THEN v.NameZh ELSE p.NameZhHans END,
                DescriptionMs = CASE WHEN LTRIM(RTRIM(p.DescriptionMs)) = N''
                    THEN CONCAT(CASE WHEN LTRIM(RTRIM(p.NameMs)) = N'' THEN v.NameMs ELSE p.NameMs END, N' · ', CASE p.Portion
                        WHEN N'1 box of 6 egg tarts' THEN N'1 kotak berisi 6 tart telur'
                        WHEN N'1 pack of 2 egg tarts' THEN N'1 pek berisi 2 tart telur'
                        WHEN N'1 bun' THEN N'1 roti bun'
                        WHEN N'1 individual main serving' THEN N'1 hidangan utama untuk seorang'
                        WHEN N'1 sandwich (2 slices)' THEN N'1 sandwic (2 keping roti)'
                        WHEN N'1 serving of toast with chicken curry' THEN N'1 hidangan roti bakar dengan kari ayam'
                        WHEN N'1 serving of 2 eggs' THEN N'1 hidangan 2 biji telur'
                        WHEN N'1 serving of 5 fish balls' THEN N'1 hidangan 5 biji bebola ikan'
                        WHEN N'1 side serving' THEN N'1 hidangan sampingan'
                        WHEN N'1 dessert cup' THEN N'1 cawan pencuci mulut'
                        WHEN N'1 bowl' THEN N'1 mangkuk'
                        WHEN N'1 regular cup (250 mL)' THEN N'1 cawan biasa (250 mL)'
                        ELSE p.Portion END) ELSE p.DescriptionMs END,
                DescriptionZhHans = CASE WHEN LTRIM(RTRIM(p.DescriptionZhHans)) = N''
                    THEN CONCAT(CASE WHEN LTRIM(RTRIM(p.NameZhHans)) = N'' THEN v.NameZh ELSE p.NameZhHans END, N' · ', CASE p.Portion
                        WHEN N'1 box of 6 egg tarts' THEN N'1盒6个蛋挞'
                        WHEN N'1 pack of 2 egg tarts' THEN N'1包2个蛋挞'
                        WHEN N'1 bun' THEN N'1个面包'
                        WHEN N'1 individual main serving' THEN N'1份单人主食'
                        WHEN N'1 sandwich (2 slices)' THEN N'1份三明治（2片面包）'
                        WHEN N'1 serving of toast with chicken curry' THEN N'1份鸡肉咖喱吐司'
                        WHEN N'1 serving of 2 eggs' THEN N'1份2个鸡蛋'
                        WHEN N'1 serving of 5 fish balls' THEN N'1份5颗鱼丸'
                        WHEN N'1 side serving' THEN N'1份配菜'
                        WHEN N'1 dessert cup' THEN N'1杯甜品'
                        WHEN N'1 bowl' THEN N'1碗'
                        WHEN N'1 regular cup (250 mL)' THEN N'1杯普通份量（250毫升）'
                        ELSE p.Portion END) ELSE p.DescriptionZhHans END
            FROM Products p
            JOIN (VALUES
                (N'SG01', N'Tart telur', N'蛋挞'),
                (N'SG02', N'Tart telur (2 biji)', N'双份蛋挞'),
                (N'SG03', N'Roti polo', N'菠萝包'),
                (N'SG04', N'Roti polo madu', N'蜂蜜菠萝包'),
                (N'R01', N'Nasi lemak istimewa', N'招牌椰浆饭'),
                (N'R02', N'Nasi lemak ayam goreng', N'炸鸡椰浆饭'),
                (N'R03', N'Nasi lemak kari ayam', N'鸡肉咖喱椰浆饭'),
                (N'R04', N'Nasi lemak rendang ayam', N'仁当鸡椰浆饭'),
                (N'R05', N'Nasi biryani rendang ayam', N'仁当鸡印度香饭'),
                (N'MS01', N'Mee siam istimewa', N'招牌米暹'),
                (N'MS02', N'Mee siam ayam goreng', N'炸鸡米暹'),
                (N'MS03', N'Mee siam kari ayam', N'鸡肉咖喱米暹'),
                (N'MS04', N'Mee siam rendang ayam', N'仁当鸡米暹'),
                (N'MS05', N'Mee siam rendang daging lembu', N'仁当牛肉米暹'),
                (N'T01', N'Roti bakar kaya kelapa', N'椰香咖椰吐司'),
                (N'T02', N'Roti bakar kaya pandan', N'香兰咖椰吐司'),
                (N'T03', N'Roti bakar gula', N'糖烤吐司'),
                (N'T04', N'Roti bakar kacang tanah', N'花生烤吐司'),
                (N'T05', N'Roti bakar telur mayonis', N'蛋黄酱鸡蛋吐司'),
                (N'C01', N'Nasi kari ayam', N'鸡肉咖喱饭'),
                (N'C02', N'Laksa kari', N'咖喱叻沙'),
                (N'C03', N'Mee pok kari kering', N'干咖喱面薄'),
                (N'C04', N'Roti bakar kari ayam', N'鸡肉咖喱吐司'),
                (N'N01', N'Char kuey teow', N'炒粿条'),
                (N'N02', N'Hor fun ayam', N'鸡肉河粉'),
                (N'N03', N'Mi udang', N'虾面'),
                (N'N04', N'Mi mamak', N'玛玛面'),
                (N'N05', N'Mee rebus', N'马来烩面'),
                (N'KH01', N'Bihun kampung istimewa', N'招牌甘榜米粉'),
                (N'KH02', N'Bihun kampung ayam goreng', N'炸鸡甘榜米粉'),
                (N'KH03', N'Bihun kampung kari ayam', N'鸡肉咖喱甘榜米粉'),
                (N'KH04', N'Bihun kampung rendang ayam', N'仁当鸡甘榜米粉'),
                (N'KH05', N'Bihun kampung rendang daging lembu', N'仁当牛肉甘榜米粉'),
                (N'V01', N'Nasi cincang vegetarian', N'素碎肉饭'),
                (N'V02', N'Laksa vegetarian', N'素叻沙'),
                (N'V03', N'Nasi ikan vegetarian sambal', N'参巴素鱼饭'),
                (N'V04', N'Nasi ikan vegetarian kari', N'咖喱素鱼饭'),
                (N'V05', N'Nasi ayam vegetarian rendang', N'仁当素鸡饭'),
                (N'S01', N'Telur separuh masak', N'半熟蛋'),
                (N'S02', N'Ayam goreng', N'炸鸡'),
                (N'S03', N'Bebola ikan kari', N'咖喱鱼丸'),
                (N'S04', N'Rojak buah', N'水果罗惹'),
                (N'S05', N'Rendang ayam', N'仁当鸡'),
                (N'M01', N'Ais mangga', N'芒果冰'),
                (N'M02', N'Mangga pomelo', N'芒果柚子甜品'),
                (N'M03', N'Aiskrim mangga pomelo', N'芒果柚子冰淇淋'),
                (N'M04', N'Sagu mangga', N'芒果西米露'),
                (N'M05', N'Sagu mangga cincau', N'芒果西米仙草'),
                (N'DS01', N'Pencuci mulut gam pic dan snow swallow', N'桃胶雪燕'),
                (N'DS02', N'Gam pic dan kulat salji', N'桃胶银耳'),
                (N'DS03', N'Longan dan kelapa laut', N'龙眼海底椰'),
                (N'DS04', N'Tang yuan pulut hitam', N'黑糯米汤圆'),
                (N'DS05', N'Tang yuan kacang merah', N'红豆汤圆'),
                (N'D01', N'Kopi', N'咖啡'),
                (N'D02', N'Kopi O', N'黑咖啡'),
                (N'D03', N'Kopi C', N'淡奶咖啡'),
                (N'D04', N'Teh susu', N'奶茶'),
                (N'D05', N'Cham Hainan', N'海南鸳鸯')
            ) v(Id, NameMs, NameZh) ON p.Id = v.Id COLLATE Latin1_General_100_BIN2
            WHERE LTRIM(RTRIM(p.NameMs)) = N'' OR LTRIM(RTRIM(p.NameZhHans)) = N''
               OR LTRIM(RTRIM(p.DescriptionMs)) = N'' OR LTRIM(RTRIM(p.DescriptionZhHans)) = N'';
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep translated or subsequently reviewed Owner copy during a rollback.
    }
}
