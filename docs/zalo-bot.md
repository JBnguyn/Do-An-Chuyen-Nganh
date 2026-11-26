# Bot Zalo (Zalo Bot Manager)

Khách nhắn cho bot Zalo của cửa hàng sẽ được **chính bot của khung chat web** trả lời. Bot dùng chung Cấu hình bot, FAQ, chốt đơn, tra đơn và chuyển cho nhân viên. Tin của khách Zalo hiện ở **Hộp thư** với nhãn "Zalo". Nhân viên trả lời ở Hộp thư thì tin được gửi sang Zalo.

Bot được tạo bằng **Zalo Bot Manager** và gọi qua Zalo Bot API (`bot-api.zaloplatforms.com`). Tài liệu chính thức: https://bot.zaloplatforms.com/docs

## Bot làm được gì trên Zalo

- **Gửi ảnh sản phẩm**: mỗi sản phẩm một ảnh, kèm chú thích (số thứ tự, tên, mã, giá, tồn kho), tối đa 4 ảnh mỗi lượt. Sản phẩm không có ảnh hoặc dư ra thì liệt kê bằng chữ. Số thứ tự giữ đúng như trên web, nên khách nói "lấy cái thứ 2" vẫn hiểu. Ảnh gửi lỗi thì gửi phần mô tả bằng chữ thay thế.
- **Gom tin liên tiếp**: khách nhắn "má phanh", rồi "vios", rồi "bn tiền" thì bot chờ khách ngừng nhắn 2,5 giây (tối đa 8 giây từ tin đầu), gộp lại và trả lời một lần. Ảnh luôn là một lượt riêng.
- **"Đang soạn tin…"**: hiện ngay khi bot bắt đầu xử lý và gửi lại mỗi 4 giây tới khi trả lời xong, kể cả khi gọi AI lâu.
- **Kết nối trên trang Admin**: dán Bot Token, web tự kiểm tra bot (`getMe`), tự sinh secret ngẫu nhiên, mã hóa token để lưu vào database và đăng ký webhook. Không phải gõ lệnh.
- **Nút "Chat qua Zalo" trên khung chat web**: Admin dán link chat Zalo của bot ở trang Zalo (trên Zalo: mở chat với bot → bấm tên bot → Chia sẻ → Sao chép link). Khung chat web hiện thanh "Không tiện chat ở đây? Chat qua Zalo", bấm vào mở thẳng bot trên Zalo. Chỉ nhận link https của Zalo; để trống thì ẩn nút. Cuộc trò chuyện trên Zalo là cuộc riêng, không mang theo lịch sử chat trên web.
- **Ngoài giờ làm việc** (cài ở Cấu hình bot → Giờ làm việc của nhân viên, áp dụng cho cả web và Zalo): lần đầu khách nhắn trong mỗi kỳ nghỉ, bot báo xin lỗi đã hết giờ làm việc của nhân viên rồi vẫn tư vấn, báo giá, lên đơn. Khách đòi gặp nhân viên thì bot không chuyển mà ghi vào Hộp thư "Chờ nhân viên" + báo Admin để liên hệ khi vào ca. Cuộc đang ở chế độ nhân viên mà nhân viên không nhắn 5 phút thì bot nhận lại. Code: `business/Common/BusinessHours.cs`, `ChatAssistant.SendAsync`.
- Nhiều khách nhắn cùng lúc được xử lý song song (tối đa 4); tin của cùng một khách thì xử lý lần lượt, đúng thứ tự.

## Code nằm ở đâu

| Phần | File |
|---|---|
| Đọc webhook, chia tin thành chữ + ảnh, gom tin | `business/Common/Zalo.cs` (`ZaloWebhook`, `ZaloText`, `ZaloBatch`) |
| Gọi Bot API (sendMessage, sendPhoto, sendChatAction, getMe, setWebhook, deleteWebhook) | `web/Services/ZaloClient.cs` |
| Lưu kết nối (token mã hóa bằng ASP.NET Data Protection) | `web/Services/ZaloConnectionStore.cs`, bảng `ZaloBotConnections` |
| Gom tin, chạy nền, "đang soạn tin" | `web/Services/ZaloBot.cs` (`ZaloInbox`, `ZaloWorker`, `ZaloBot`) |
| Webhook `/zalo/webhook` + trang Admin `/Zalo` | `web/Controllers/ZaloController.cs`, `web/Views/Zalo/Index.cshtml` |
| Kênh của hội thoại | `ChatConversation.Channel` |

Khách Zalo không có tài khoản web nên dùng mã khách `zalo:{chat_id}`. Đơn đặt trong chat cũng gắn với mã này (`Customer.UserId`).

## Cài đặt

1. **Tạo bot**: trên app Zalo, tìm OA **Zalo Bot Manager** → chọn **Tạo bot** → đặt tên (phải bắt đầu bằng "Bot"). Zalo nhắn về **Bot Token**.
2. **Mở ngrok** (Zalo chỉ gửi tới địa chỉ https công khai), để cửa sổ này chạy:
   ```powershell
   ngrok http 5157
   ```
3. **Chạy web** ở một terminal khác (lần đầu tự tạo bảng mới):
   ```powershell
   dotnet run --project web --launch-profile http
   ```
4. Đăng nhập Admin → menu **Zalo** → dán **Bot Token** và địa chỉ `https://….ngrok-free.app` → bấm **Kết nối**.
5. Mở Zalo, tìm bot và nhắn thử.

ngrok đổi địa chỉ (bản miễn phí đổi mỗi lần chạy lại) thì vào trang **Zalo**, dán địa chỉ mới ở ô "Đổi địa chỉ" rồi bấm **Đăng ký lại**.

Cách cũ vẫn dùng được: đặt `Zalo:BotToken`, `Zalo:WebhookSecret`, `Zalo:PublicBaseUrl` bằng User Secrets. Cấu hình này chỉ được dùng khi trang Admin chưa kết nối bot nào.

## Lưu ý

- Webhook kiểm tra header `X-Bot-Api-Secret-Token`. Sai hoặc thiếu thì trả 403.
- Token mã hóa bằng khóa Data Protection của máy đang chạy web. Chép database sang máy khác thì phải kết nối lại bot.
- Bot chỉ trả lời chat riêng, không trả lời trong nhóm. Sticker, ghi âm, file thì bot nhắn khách gửi chữ hoặc ảnh.
- Mỗi tin và mỗi ảnh bot gửi đều tính vào hạn mức tin nhắn hằng tháng của bot (lỗi 429 khi hết hạn mức).
- Ảnh sản phẩm upload lên web (`/uploads/...`) được web đọc file và **tải thẳng lên Zalo** (multipart, tối đa 10MB), vì Zalo không tải được ảnh qua ngrok bản miễn phí (bị trang cảnh báo của ngrok chặn). Ảnh là link https ở web khác thì Zalo tự tải (tối đa 2MB). Zalo nhận JPG / PNG / WEBP.
- Tin gửi qua Zalo **không kèm link** trang sản phẩm (ngrok miễn phí hiện trang cảnh báo và trang sản phẩm yêu cầu đăng nhập), chỉ có ảnh, tên, mã, giá, tồn kho.
- Bot Token nằm trong URL gọi API, nên web tắt log của HttpClient cho Zalo để token không lọt ra log.

## Chăm sóc xe qua Zalo

### Bot đoán bệnh xe theo triệu chứng (web + Zalo)

Khách tả triệu chứng ("phanh kêu ken két", "xe khó nổ buổi sáng", "máy nóng quá"...) thì bot trả lời:
mức độ nguy hiểm (🔴 nên dừng xe / 🟠 kiểm tra sớm / 🟢 theo dõi), 2-3 nguyên nhân thường gặp, lời khuyên,
và phụ tùng liên quan (ưu tiên đúng dòng xe của khách nếu khách đã khai ở Xe của tôi). Tả chung chung ("xe kêu lạ")
thì bot hỏi lại một câu ("kêu lúc phanh, qua ổ gà hay đánh lái?").

- Không dùng AI để đoán: mọi câu trả lời lấy từ bảng triệu chứng soạn sẵn trong `business/Common/CarDiagnosis.cs`
  (16 triệu chứng + 2 câu hỏi lại). Muốn thêm triệu chứng thì thêm một dòng vào bảng.
- Chỉ chẩn đoán khi khách đang xem hàng (không chen vào lúc đang hỏi tên, địa chỉ đặt hàng).
- Khách nhắn "lấy cái thứ 1" là đặt phụ tùng bot vừa gợi ý.

### Bot Zalo tự nhắc bảo dưỡng

1. Liên kết Zalo với tài khoản web (bảng `ZaloAccountLinks`), một trong hai cách:
   - **Khách tự làm:** vào **Xe của tôi** → **Lấy mã liên kết Zalo** → nhắn mã 6 số cho bot (mã dùng 15 phút). Bot trả lời "Đã liên kết".
   - **Admin làm thay** (khách không rành công nghệ): khách nhắn bot một tin bất kỳ (Zalo chỉ cho bot nhắn tới người đã nhắn bot trước).
     Admin vào **Hộp thư** → mở hội thoại Zalo → khung **Liên kết tài khoản** → tìm tài khoản (tên đăng nhập, email, tên, SĐT) → **Liên kết**.
     Bot nhắn báo cho khách. Chọn nhầm thì bấm **Hủy liên kết**. Không liên kết được với tài khoản Admin.
     Code: `ZaloCareService.AdminLinkAsync` / `UnlinkChatAsync` / `SearchAccountsAsync`, `InboxController.LinkAccount` / `UnlinkAccount`.
2. Hệ thống **ước tính ngày tới hạn** của từng hạng mục: số km còn lại / số km xe chạy mỗi ngày (tính từ lần bảo dưỡng
   gần nhất tới lần cập nhật km; chưa đủ dữ liệu thì coi 40 km/ngày), hoặc theo tháng với hạng mục tính theo thời gian.
   `ZaloReminderJob` quét lúc 9:00 mỗi ngày nhưng chỉ nhắn **một lần cho mỗi lần tới hạn, khi còn khoảng 7 ngày**
   (quá hạn mà chưa nhắc thì nhắc một lần), kèm ngày dự kiến và ảnh phụ tùng hợp xe. Mỗi xe tối đa một tin mỗi tuần
   (các hạng mục gom chung một tin). Khách báo "thay rồi" thì lần tới hạn sau mới nhắc tiếp, nên khách không bị nhắn hằng ngày.
   Quy tắc ở `business/Common/ZaloCare.cs`, lịch sử ở bảng `MaintenanceReminders`.
3. Khách trả lời ngay trên Zalo:
   - "lấy cái thứ 1" → đặt hàng như bình thường;
   - "thay rồi" → ghi nhận đã bảo dưỡng các hạng mục vừa nhắc;
   - "xe chạy 52.000 km" → cập nhật số km, bot báo lại hạng mục cần chú ý.
4. Admin → **Zalo** → **Chạy nhắc ngay** để demo không phải chờ 9:00 (tick "Bỏ qua giới hạn (để demo)" để nhắc lại xe vừa nhắc).

Code: `business/Common/ZaloCare.cs`, `MaintenanceReminderText.cs`, `business/Implementations/ZaloCareService.cs`,
`web/Services/ZaloReminders.cs` (mã liên kết, gửi nhắc, job), `ZaloBot.CareReplyAsync`.
