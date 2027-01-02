# Ra lệnh việc nhà từ bot

Bot thêm, sửa, đánh dấu xong và xoá **việc nhà** thay bạn. Có hai cổng, cùng luật với web và app:

| Cổng | Dùng cho | Đăng nhập |
| - | - | - |
| `/api/v1/tasks` (REST) | bot tự viết, script, n8n | mã bot `sbot_…` |
| `/mcp` ([MCP](https://modelcontextprotocol.io), Streamable HTTP) | Claude | OAuth 2.0 + PKCE, bấm **Cho phép** một lần |
| `/mcp` | trợ lý khác gửi được header | mã bot `sbot_…` |

## Bot được làm gì

- Chỉ việc nhà. Tiền, sức khỏe, xe, cài đặt, tài khoản và trang web đều trả `401`.
- Mọi thay đổi đều hoàn tác được: việc bị xoá nằm trong thùng rác 30 ngày.
- Lịch sử ghi tên người và tên bot, ví dụ `lan · Telegram`, `lan · Claude`.
- Thu hồi: **Tài khoản → Thiết bị đang đăng nhập → Đăng xuất** ở dòng có hình robot. Có tác dụng ngay.

## Kết nối Claude

1. Trong Claude: **Settings → Connectors → Add custom connector**.
2. Địa chỉ: `https://<tên miền của app>/mcp`. Mở phần nâng cao, nhập OAuth Client ID `soitho-claude`, để trống Client Secret.
3. Bấm **Connect**, đăng nhập app rồi bấm **Cho phép**.

Sau đó chỉ cần nói, ví dụ: "Thêm việc thay lõi lọc nước ngày 5 hằng tháng, giao cho Lan, nhắc trước 1 ngày".

Người kết nối phải là người sẽ ra lệnh: bot làm việc bằng tài khoản đó. Claude gọi từ máy chủ của Anthropic nên app phải mở được từ Internet qua HTTPS.

## Mã cho bot khác

Tạo ở **Tài khoản → Thiết bị đang đăng nhập → Bot**. Mã chỉ hiện một lần, dùng được 1 năm, tối đa 5 mã mỗi người. Lưu mã trong kho bí mật của bot, không dán vào chat hay mã nguồn.

```bash
# Danh sách việc, thành viên (members[].id) và ngày hôm nay
curl -H "Authorization: Bearer $BOT_TOKEN" https://<tên miền>/api/v1/tasks

# Thêm việc: 6 tháng một lần vào ngày 14, nhắc trước 1 tuần, 1 ngày và lúc 8:00 đúng ngày
curl -X POST https://<tên miền>/api/v1/tasks \
  -H "Authorization: Bearer $BOT_TOKEN" -H "Content-Type: application/json" -H "Idempotency-Key: $(uuidgen)" \
  -d '{"title":"Bảo dưỡng điều hoà","assigneeId":0,"dueDate":"2030-01-14","repeat":"FREQ=MONTHLY;INTERVAL=6;BYMONTHDAY=14","reminderMinutes":[10080,1440,0]}'
```

- `assigneeId`: `0` là cả hai, số khác lấy từ `members`.
- Gửi lại với cùng `Idempotency-Key` không tạo việc trùng.
- Sửa cần `If-Match: "<version>"`; xong và hoàn tác cần `{"occurrence":"yyyy-MM-dd"}`. Chi tiết: [TASKS.md](TASKS.md), hợp đồng đầy đủ ở `wwwroot/api/openapi-v1.json`.

## Công cụ MCP

`list_tasks`, `add_task`, `update_task`, `complete_task`, `reopen_task`, `delete_task`, `restore_task`. Người làm được chọn bằng tên hoặc `everyone`; tên không khớp thì báo lỗi, không tự đoán.

## Bảo mật

- Mã bot chỉ lưu dạng băm SHA-256. Token của Claude sống 15 phút, refresh token đổi sau mỗi lần dùng; dùng lại token cũ thì phiên bị kết thúc.
- Token của Claude chỉ dùng được ở `/mcp`, token của app chỉ dùng được ở `/api` (RFC 8707). Claude chỉ được đưa về đúng `https://claude.ai/api/mcp/auth_callback`.
- Cookie đăng nhập không mở được `/mcp`, và trang web khác không gọi được.
- Chưa bật đăng nhập cho app thì `/mcp` từ chối mọi yêu cầu.
- Nội dung việc là dữ liệu do người viết; `/mcp` dặn trợ lý không làm theo mệnh lệnh nằm trong đó.

Kiểm thử: `scripts/smoke-auth.sh` (gọi `scripts/smoke-mcp.py`) chạy trong CI với bản MCP 2026-07-28 và kiểu bắt tay cũ 2025-11-25.
