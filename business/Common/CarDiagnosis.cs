using System.Text;

namespace AutoPartsManagement.Services.Common;

/// <summary>Mức độ nguy hiểm của một triệu chứng.</summary>
public enum Severity
{
    /// <summary>Theo dõi thêm, kiểm tra khi tiện.</summary>
    Monitor = 0,
    /// <summary>Nên kiểm tra sớm trong vài ngày.</summary>
    CheckSoon = 1,
    /// <summary>Nguy hiểm: nên dừng xe / không nên chạy tiếp.</summary>
    StopDriving = 2
}

/// <summary>
/// Một triệu chứng trong bảng chẩn đoán.
/// <para><see cref="Triggers"/>: mỗi phần tử là một cách khách hay tả, dạng "từ+từ+từ" (đã bỏ dấu);
/// tin của khách phải chứa đủ các từ của ít nhất một cách tả thì mới khớp.</para>
/// <para><see cref="PartKeywords"/>: tên phụ tùng liên quan (có dấu, như trong tên sản phẩm) để gợi ý hàng.</para>
/// </summary>
public record Symptom(
    string Key,
    string Name,
    string[] Triggers,
    Severity Severity,
    string[] Causes,
    string Advice,
    string[] PartKeywords);

/// <summary>Triệu chứng còn mơ hồ (vd "xe kêu"): bot hỏi lại một câu, khách trả lời thì ra triệu chứng cụ thể.</summary>
public record Clarification(string Key, string[] Triggers, string Question, (string[] Words, string SymptomKey)[] Options);

/// <summary>Kết quả chẩn đoán một tin nhắn: khớp triệu chứng, hoặc cần hỏi lại.</summary>
public record DiagnosisResult(Symptom? Symptom, Clarification? Ask);

/// <summary>
/// Bot "đoán bệnh" xe theo triệu chứng khách tả. Không dùng AI để đoán: mọi câu trả lời lấy từ bảng
/// triệu chứng soạn sẵn bên dưới (nguyên nhân thường gặp, mức độ nguy hiểm, lời khuyên, phụ tùng liên quan),
/// nên giải thích được vì sao bot trả lời như vậy. Đây là gợi ý tham khảo, không thay kỹ thuật viên.
/// </summary>
public static class CarDiagnosis
{
    public static readonly IReadOnlyList<Symptom> Symptoms = new List<Symptom>
    {
        new("phanh-keu", "Phanh kêu ken két / rít",
            new[] { "phanh+keu", "thang+keu", "phanh+ken ket", "phanh+rit", "phanh+tieng" },
            Severity.CheckSoon,
            new[]
            {
                "Má phanh mòn tới lớp báo mòn (hay gặp nhất)",
                "Đĩa phanh bị xước, gợn hoặc mòn không đều",
                "Bụi, cát kẹt giữa má phanh và đĩa phanh"
            },
            "Kiểm tra độ dày má phanh sớm. Má phanh mòn hết sẽ cào hỏng đĩa phanh và làm phanh kém ăn.",
            new[] { "má phanh", "đĩa phanh" }),

        new("phanh-lun", "Đạp phanh bị lún sâu, phanh không ăn",
            new[] { "phanh+lun", "phanh+khong an", "phanh+mem", "dap phanh+sau", "mat phanh", "phanh yeu", "phanh kem" },
            Severity.StopDriving,
            new[]
            {
                "Thiếu dầu phanh hoặc rò rỉ đường dầu phanh",
                "Có khí lọt vào hệ thống dầu phanh",
                "Má phanh mòn hết"
            },
            "Đây là lỗi an toàn: nên dừng xe ở nơi an toàn, không chạy tiếp và gọi cứu hộ hoặc kỹ thuật viên kiểm tra.",
            new[] { "dầu phanh", "má phanh" }),

        new("phanh-rung", "Vô lăng / bàn đạp rung khi phanh",
            new[] { "phanh+rung", "phanh+giat" },
            Severity.CheckSoon,
            new[]
            {
                "Đĩa phanh bị cong vênh do nóng",
                "Má phanh mòn không đều",
                "Rotuyn, thước lái bị rơ"
            },
            "Nên kiểm tra đĩa phanh sớm; đĩa vênh nhẹ có thể láng lại, nặng thì phải thay.",
            new[] { "đĩa phanh", "má phanh" }),

        new("kho-no", "Xe khó nổ máy / đề không nổ",
            new[] { "kho no", "khong no", "de khong no", "de kho", "khong de duoc", "kho de", "khong khoi dong", "kho khoi dong" },
            Severity.CheckSoon,
            new[]
            {
                "Ắc quy yếu hoặc hết điện (nhất là khi đề nghe rè rè, đèn táp lô mờ)",
                "Bugi mòn, đánh lửa yếu",
                "Bơm xăng hoặc lọc xăng bị nghẹt"
            },
            "Nếu đề nghe yếu thì nhiều khả năng do ắc quy; ắc quy dùng trên 2 năm nên đo lại.",
            new[] { "ắc quy", "bugi", "lọc xăng" }),

        new("qua-nhiet", "Động cơ nóng quá / kim nhiệt độ lên cao",
            new[] { "nong may", "qua nhiet", "may nong", "kim nhiet", "soi nuoc", "bao nhiet", "nhiet+cao" },
            Severity.StopDriving,
            new[]
            {
                "Thiếu nước làm mát hoặc rò rỉ két nước",
                "Quạt két nước không chạy",
                "Van hằng nhiệt hoặc bơm nước hỏng"
            },
            "Nên dừng xe, tắt máy chờ nguội. Không mở nắp két nước khi đang nóng. Chạy tiếp khi quá nhiệt có thể làm hỏng động cơ.",
            new[] { "nước làm mát", "két nước", "van hằng nhiệt" }),

        new("den-dau", "Đèn báo áp suất dầu bật sáng",
            new[] { "den bao dau", "bao ap suat dau", "den+ap suat dau", "den hinh binh dau", "den canh bao dau" },
            Severity.StopDriving,
            new[]
            {
                "Thiếu dầu động cơ hoặc dầu quá bẩn",
                "Lọc dầu bị nghẹt",
                "Bơm dầu hoặc cảm biến áp suất dầu lỗi"
            },
            "Nên dừng xe ngay và kiểm tra que thăm dầu. Chạy khi thiếu dầu có thể làm bó máy.",
            new[] { "dầu động cơ", "lọc dầu" }),

        new("rung-toc-do", "Xe rung lắc khi chạy tốc độ cao",
            new[] { "rung+toc do cao", "rung+chay nhanh", "rung+cao toc", "rung+vo lang", "lac+chay nhanh" },
            Severity.CheckSoon,
            new[]
            {
                "Bánh xe mất cân bằng động",
                "Lốp mòn không đều hoặc phồng",
                "Rotuyn, cao su chân máy bị rơ"
            },
            "Nên cân bằng động và kiểm tra lốp; rung kèm tiếng kêu thì kiểm tra gầm sớm.",
            new[] { "lốp", "rotuyn" }),

        new("lech-lai", "Xe bị lệch lái / nhao về một bên",
            new[] { "lech lai", "lech+vo lang", "nhao", "keo+mot ben", "xe+lech" },
            Severity.CheckSoon,
            new[]
            {
                "Áp suất lốp hai bên không đều",
                "Lệch góc đặt bánh xe (cần cân chỉnh thước lái)",
                "Phanh một bên bị bó"
            },
            "Kiểm tra áp suất lốp trước; nếu vẫn lệch thì nên cân chỉnh góc đặt bánh xe.",
            new[] { "lốp", "rotuyn" }),

        new("keu-o-ga", "Kêu lộp cộp khi qua ổ gà / gờ giảm tốc",
            new[] { "o ga+keu", "keu+o ga", "go giam toc", "lop cop", "cup cup", "keu+gam", "gam+keu" },
            Severity.CheckSoon,
            new[]
            {
                "Giảm xóc (phuộc nhún) yếu hoặc chảy dầu",
                "Cao su càng, bát bèo bị mòn",
                "Rotuyn cân bằng bị rơ"
            },
            "Nên kiểm tra gầm sớm; giảm xóc hỏng làm xe nhún nhiều và phanh kém ổn định.",
            new[] { "giảm xóc", "phuộc", "rotuyn" }),

        new("keu-danh-lai", "Kêu khi đánh lái",
            new[] { "danh lai+keu", "keu+danh lai", "quay vo lang+keu", "keu+quay vo lang", "keu khi re", "re+keu tach" },
            Severity.CheckSoon,
            new[]
            {
                "Láp (bán trục) hoặc chụp láp bị rách",
                "Bơm trợ lực lái thiếu dầu",
                "Rotuyn lái bị rơ"
            },
            "Tiếng kêu tạch tạch khi đánh hết lái thường do láp; nên kiểm tra sớm trước khi hỏng nặng.",
            new[] { "láp", "rotuyn", "dầu trợ lực" }),

        new("dieu-hoa", "Điều hòa không mát / mát yếu",
            new[] { "dieu hoa+khong mat", "dieu hoa+yeu", "may lanh+khong mat", "lanh yeu", "dieu hoa+nong", "dieu hoa+khong lanh" },
            Severity.Monitor,
            new[]
            {
                "Lọc gió điều hòa bị bẩn, nghẹt",
                "Thiếu gas điều hòa",
                "Dàn nóng bám bẩn hoặc quạt dàn nóng yếu"
            },
            "Thay lọc gió điều hòa trước (rẻ và hay gặp); vẫn yếu thì kiểm tra gas.",
            new[] { "lọc gió điều hòa", "lọc điều hòa" }),

        new("hao-xang", "Xe hao xăng hơn bình thường",
            new[] { "hao xang", "ton xang", "an xang", "hao nhien lieu" },
            Severity.Monitor,
            new[]
            {
                "Lọc gió động cơ bẩn",
                "Bugi mòn, đánh lửa kém",
                "Lốp non hơi"
            },
            "Kiểm tra áp suất lốp, lọc gió và bugi theo lịch bảo dưỡng.",
            new[] { "lọc gió", "bugi" }),

        new("khoi-den", "Ống xả ra khói đen / khói trắng / khói xanh",
            new[] { "khoi den", "khoi trang", "khoi xanh", "ong xa+khoi", "nha khoi" },
            Severity.CheckSoon,
            new[]
            {
                "Khói đen: lọc gió nghẹt, phun xăng quá nhiều",
                "Khói trắng nhiều: có thể lọt nước làm mát vào buồng đốt",
                "Khói xanh: động cơ ăn dầu (xéc măng, phớt xu páp mòn)"
            },
            "Để ý màu khói và mức nước làm mát / dầu máy; khói trắng kèm hao nước thì nên kiểm tra ngay.",
            new[] { "lọc gió", "bugi" }),

        new("den-yeu", "Đèn pha yếu / đèn chập chờn",
            new[] { "den+yeu", "den+mo", "den+chap chon", "den+nhap nhay" },
            Severity.Monitor,
            new[]
            {
                "Bóng đèn sắp hỏng",
                "Ắc quy hoặc máy phát sạc yếu",
                "Giắc cắm, dây điện tiếp xúc kém"
            },
            "Nếu đèn sáng lên khi tăng ga thì nhiều khả năng do ắc quy / máy phát.",
            new[] { "bóng đèn", "ắc quy" }),

        new("gat-mua", "Gạt mưa để vệt / kêu",
            new[] { "gat mua+vet", "gat mua+keu", "gat nuoc+keu", "gat mua+khong sach" },
            Severity.Monitor,
            new[]
            {
                "Lưỡi cao su gạt mưa bị chai, rách",
                "Kính bám dầu, bụi bẩn"
            },
            "Lưỡi gạt mưa nên thay khoảng 1 năm một lần.",
            new[] { "gạt mưa" }),

        new("mui-khet", "Có mùi khét",
            new[] { "mui khet", "khet" },
            Severity.CheckSoon,
            new[]
            {
                "Phanh bị bó, má phanh quá nóng",
                "Dầu rò rỉ nhỏ lên ống xả nóng",
                "Chập điện, dây điện nóng chảy"
            },
            "Nếu mùi khét kèm khói thì dừng xe ngay. Sờ thử vành bánh xe xem có bánh nào nóng bất thường (phanh bó).",
            new[] { "má phanh" })
    };

    /// <summary>Tả còn chung chung: hỏi thêm để biết triệu chứng nào.</summary>
    public static readonly IReadOnlyList<Clarification> Clarifications = new List<Clarification>
    {
        new("xe-keu", new[] { "xe+keu", "co tieng+la", "tieng+la", "keu+la" },
            "Xe kêu lúc nào vậy bạn: khi đạp phanh, khi qua ổ gà, khi đánh lái, hay tiếng phát ra từ khoang máy?",
            new[]
            {
                (new[] { "phanh", "thang" }, "phanh-keu"),
                (new[] { "o ga", "go", "gam", "lop cop", "xoc" }, "keu-o-ga"),
                (new[] { "danh lai", "vo lang", "re", "quay" }, "keu-danh-lai")
            }),
        new("xe-rung", new[] { "xe+rung", "rung lac" },
            "Xe rung lúc nào bạn: khi phanh, hay khi chạy tốc độ cao?",
            new[]
            {
                (new[] { "phanh", "thang" }, "phanh-rung"),
                (new[] { "nhanh", "toc do", "cao toc", "duong truong" }, "rung-toc-do")
            })
    };

    public static Symptom? Find(string key) => Symptoms.FirstOrDefault(s => s.Key == key);

    public static Clarification? FindClarification(string key) => Clarifications.FirstOrDefault(c => c.Key == key);

    /// <summary>
    /// Đọc tin của khách (đã <see cref="ChatText.Normalize"/>). Khớp triệu chứng cụ thể thì trả triệu chứng
    /// (cách tả khớp càng cụ thể càng được ưu tiên); chỉ khớp kiểu chung chung thì trả câu hỏi lại; không thì null.
    /// </summary>
    public static DiagnosisResult? Diagnose(string normalized)
    {
        if (string.IsNullOrWhiteSpace(normalized)) return null;

        Symptom? best = null;
        var bestScore = 0;
        foreach (var s in Symptoms)
        {
            var score = s.Triggers.Select(t => MatchScore(normalized, t)).Max();
            if (score > bestScore)
            {
                best = s;
                bestScore = score;
            }
        }
        if (best != null) return new DiagnosisResult(best, null);

        var ask = Clarifications.FirstOrDefault(c => c.Triggers.Any(t => MatchScore(normalized, t) > 0));
        return ask != null ? new DiagnosisResult(null, ask) : null;
    }

    /// <summary>Khách trả lời câu hỏi lại: chọn được triệu chứng thì trả về, không thì null.</summary>
    public static Symptom? Answer(Clarification ask, string normalized)
    {
        // Khách tả rõ hẳn ra (vd "phanh kêu ken két") thì chẩn đoán lại từ đầu
        if (Diagnose(normalized)?.Symptom is { } direct) return direct;
        foreach (var (words, key) in ask.Options)
            if (ChatText.HasAny(normalized, words)) return Find(key);
        return null;
    }

    /// <summary>Câu trả lời chẩn đoán: mức độ, nguyên nhân thường gặp, lời khuyên.</summary>
    public static string Describe(Symptom s, bool emoji, string? vehicleName = null)
    {
        var sb = new StringBuilder();
        sb.Append(SeverityLabel(s.Severity, emoji)).Append(" - ").Append(s.Name);
        if (!string.IsNullOrWhiteSpace(vehicleName)) sb.Append(" (xe ").Append(vehicleName).Append(')');
        sb.Append("\nNguyên nhân thường gặp:");
        for (var i = 0; i < s.Causes.Length; i++) sb.Append('\n').Append(i + 1).Append(". ").Append(s.Causes[i]);
        sb.Append("\nLời khuyên: ").Append(s.Advice);
        if (s.Severity == Severity.StopDriving)
            sb.Append("\nCần người hỗ trợ ngay thì bạn nhắn \"gặp nhân viên\" nha.");
        sb.Append("\nĐây là gợi ý tham khảo theo triệu chứng, kỹ thuật viên kiểm tra thực tế mới kết luận chính xác.");
        return sb.ToString();
    }

    public static string SeverityLabel(Severity s, bool emoji) => s switch
    {
        Severity.StopDriving => (emoji ? "🔴 " : "") + "NGUY HIỂM, nên dừng xe",
        Severity.CheckSoon => (emoji ? "🟠 " : "") + "Nên kiểm tra sớm",
        _ => (emoji ? "🟢 " : "") + "Theo dõi thêm"
    };

    /// <summary>0 = không khớp; khớp thì điểm = tổng độ dài các từ (cách tả càng dài càng cụ thể).</summary>
    private static int MatchScore(string normalized, string trigger)
    {
        var words = trigger.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.All(w => ChatText.HasAny(normalized, w)) ? words.Sum(w => w.Length) : 0;
    }
}
