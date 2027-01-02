# Việc nhà (việc cần làm chung)

Một danh sách việc cho cả nhà, xem và sửa ở web (tab **Việc nhà**) và app điện thoại; Home Assistant hiển thị lại.

- **Người làm**: một người hoặc *Cả hai* (ai làm xong trước thì xong).
- **Hạn**: ngày, hoặc ngày kèm giờ, theo giờ Việt Nam. Việc không có giờ được nhắc từ 8:00 sáng.
- **Lặp lại**: lưu theo RRULE của RFC 5545 (`DAILY`, `WEEKLY` + `BYDAY`, `MONTHLY` + `BYMONTHDAY`, `YEARLY`, `INTERVAL`, `UNTIL`). Chuẩn này bỏ qua ngày không tồn tại, nên ngày 31 được lưu là ngày cuối tháng (`BYMONTHDAY=-1`), ngày 29 và 30 là ngày cuối cùng có trong tháng (`BYSETPOS=-1`).
- **Tính từ ngày làm gần nhất**: hạn mới tính từ hôm làm xong, dùng cho việc như thay lõi lọc nước.
- **Đánh dấu xong** gửi kèm ngày của lượt đó, nên hai người cùng bấm chỉ tính một lần. Lượt bị lỡ không dồn lại. Chỉ hoàn tác được lần xong gần nhất.
- **Xoá**: việc nằm trong thùng rác 30 ngày. Việc đã xong giữ 1 năm.
- **Nhắc đúng giờ**: mỗi người chọn một nơi, app hoặc Home Assistant, trong *Nhắc việc của tôi*. Trang web không tự gửi nhắc việc.
- **Không hiện trên Home Assistant**: cho việc không muốn khách thấy trên tablet. Cả nhà vẫn thấy trên web và app.

## API

Hợp đồng: `wwwroot/api/openapi-v1.json` (`/api/v1/tasks`) và `wwwroot/api/openapi-ha.json` (`/api/v1/ha/tasks`).

- Thêm: gửi `Idempotency-Key` (UUID) để gửi lại không tạo việc trùng.
- Sửa: gửi `If-Match: "<version>"`; `412` nghĩa là người kia vừa sửa.
- Xong, hoàn tác: gửi `{"occurrence": "yyyy-MM-dd"}`; `409` nghĩa là việc đã chuyển sang lượt khác.

Bot và Claude thêm, sửa việc qua API này hoặc qua MCP: xem [BOT-API.md](BOT-API.md).

Home Assistant chỉ đọc danh sách, và đánh dấu xong hoặc hoàn tác khi mã được cho phép: xem [HOME-ASSISTANT.md](HOME-ASSISTANT.md).

## App điện thoại

- Trang web: widget **Việc cần làm của hai vợ chồng** nằm đầu màn Tổng quan, cùng các widget tài chính (bấm vào để xem chi tiết).
- Tab **Việc nhà**, và widget **Việc cần làm của hai vợ chồng** ở Tổng quan (việc đang mở của cả hai người, bấm tiêu đề để mở tab Việc nhà).
- App hẹn sẵn tối đa 50 lần nhắc gần nhất trong máy (iOS chỉ giữ 64), nên nhắc được cả khi mất mạng. Lịch nhắc được làm mới mỗi lần mở app: việc người kia vừa thêm chỉ được hẹn sau khi mở app.
- Android hỏi quyền "Chuông báo và lời nhắc". Không cho phép thì vẫn nhắc nhưng có thể trễ.
- Nút trên thông báo: **Xong** (mở app rồi đánh dấu), **Nhắc lại sau 1 giờ** (không cần mở app).
- Đăng xuất thì xoá hết lịch nhắc trong máy.

## Đọc ghi chép viết tay

Tab "Việc nhà" có nút **Đọc ghi chép viết tay** (web) và API `POST /api/v1/tasks/read-note` cho app.

1. Chụp hoặc chọn tối đa 3 ảnh (JPEG/PNG, mỗi ảnh ≤ 8 MB). Ảnh chỉ nằm trong bộ nhớ, không lưu.
2. AI nhà (qwen3-vl, cùng luồng với nhãn thực phẩm) **chỉ chép** từng dòng: tên việc, ghi chú, ngày, giờ, người được giao, dấu quan trọng, dòng khó đọc.
3. Server kiểm tra lại bằng code: ngày/giờ sai thì bỏ trống và cảnh báo (không đoán), ngày đã qua thì cảnh báo, tên không khớp ai thì giao cho cả hai, tên việc trùng việc đang mở thì bỏ tích sẵn.
4. Người dùng xem danh sách, sửa, bỏ tích dòng không cần, rồi bấm thêm. Lúc này mới ghi vào to-do (`POST /api/v1/tasks/batch`, tối đa 50 việc, mỗi việc một khóa chống trùng, việc lỗi không chặn việc khác).

Không có gì được ghi trước khi người dùng xác nhận, vì chữ viết tay dễ đọc sai. Việc lặp lại (RRULE) không đọc từ ảnh; thêm tay sau nếu cần.
