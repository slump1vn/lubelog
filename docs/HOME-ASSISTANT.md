# Tích hợp Home Assistant

Home Assistant (HA) **chỉ đọc** từ app này: hiện dashboard tài chính của tài khoản chung, và nhắc thay dầu, bảo dưỡng xe qua thông báo trên iPhone. HA không ghi, không sửa được gì trong app.

```
 Home Assistant (192.168.20.3) --GET, Bearer hass_…--> app (192.168.100.121:8080)
   rest sensor, 10 phút/lần          /api/v1/ha/summary   (tài chính + nhắc xe, 1 lần gọi)
   dashboard "Sói & Thỏ"             /api/v1/ha/reminders (chỉ phần xe)
   thông báo qua app HA Companion
```

Hợp đồng API: [`wwwroot/api/openapi-ha.json`](../wwwroot/api/openapi-ha.json). File cấu hình HA: thư mục [`homeassistant/`](../homeassistant/).

## Bảo mật (đọc trước)

- Mã truy cập của HA là loại **riêng, chỉ đọc**: dạng `hass_<số>.<chuỗi ngẫu nhiên>`, dài hạn (1 năm), chỉ dùng được cho `GET /api/v1/ha/*`. Với mọi đường dẫn khác (trang web, `/api/v1/finance/*`, ghi dữ liệu) nó đều bị từ chối `401`.
- Server chỉ lưu **băm SHA-256** của mã, không lưu mã. Mã hiện **một lần duy nhất** khi tạo.
- Không có số tài khoản ngân hàng trong dữ liệu trả về. Số dư, thu chi, hạn mức và nhắc xe thì có, nên **ai vào được HA đều thấy**. Hãy giữ HA sau đăng nhập mạnh, và đừng chia sẻ dashboard này cho khách.
- Mã nằm trong `secrets.yaml` của HA. Đừng dán vào chat, ảnh chụp màn hình hay git.
- Mất mã hoặc nghi lộ: web → **Tài khoản → Thiết bị đang đăng nhập** → bấm *Sign out* ở dòng "Home Assistant · …". Mã chết ngay. Đổi mật khẩu hoặc đổi quyền cũng tự đăng xuất mã.
- Mỗi người dùng tạo tối đa 5 mã cùng lúc (ví dụ HA chính và một HA thử nghiệm).
- Mã luôn hiện quyền của người tạo: nhắc xe chỉ gồm các xe người đó được xem; tài chính là của hộ gia đình.

## Cài đặt (khoảng 10 phút)

1. **Tạo mã.** Đăng nhập web, mở **Tài khoản → Thiết bị đang đăng nhập**, kéo xuống mục *Home Assistant*, bấm **Create a code for Home Assistant**, sao chép mã ngay.
2. **Thêm vào `secrets.yaml` của HA** (mẫu ở `homeassistant/secrets.example.yaml`):
   ```yaml
   soitho_summary_url: "http://192.168.100.121:8080/api/v1/ha/summary?withinDays=14&withinKm=500"
   soitho_auth: "Bearer hass_…"
   ```
   HA ở `192.168.20.3` phải gọi được `192.168.100.121:8080` (hai mạng con khác nhau, kiểm tra tường lửa/VLAN). Nếu bị chặn, dùng `https://finance.digifusion.vn/api/v1/ha/summary?...` (mã đi qua HTTPS, an toàn hơn khi qua mạng). Trong LAN, mã đi bằng HTTP thường: chấp nhận được trong mạng nhà, nhưng nên ưu tiên HTTPS nếu HA và VM không cùng mạng tin cậy.
3. **Bật packages** trong `configuration.yaml` (nếu chưa có):
   ```yaml
   homeassistant:
     packages: !include_dir_named packages
   ```
   rồi chép `homeassistant/packages/soitho.yaml` vào `packages/soitho.yaml`.
4. **Đổi tên dịch vụ thông báo**: trong `soitho.yaml`, thay `notify.mobile_app_iphone_soi` và `notify.mobile_app_iphone_tho` bằng tên thật của hai iPhone (HA → Công cụ nhà phát triển → Dịch vụ → gõ `notify.mobile_app`). Hai iPhone cần cài app *Home Assistant Companion* và bật thông báo.
5. **Thêm dashboard**: chép `homeassistant/dashboards/soitho.yaml` vào `dashboards/soitho.yaml` và thêm vào `configuration.yaml`:
   ```yaml
   lovelace:
     dashboards:
       lovelace-soitho:
         mode: yaml
         title: Sói & Thỏ
         icon: mdi:piggy-bank
         show_in_sidebar: true
         filename: dashboards/soitho.yaml
   ```
6. **Kiểm tra cấu hình** (Công cụ nhà phát triển → YAML → Kiểm tra cấu hình), rồi **khởi động lại HA**.

### Thử API từ máy tính trước khi cài vào HA

```powershell
# PowerShell: dán mã vào biến, KHÔNG gõ thẳng vào lệnh để khỏi lưu trong lịch sử
$t = Read-Host "Mã Home Assistant" -AsSecureString
$plain = [System.Net.NetworkCredential]::new("", $t).Password
Invoke-RestMethod "http://192.168.100.121:8080/api/v1/ha/summary" -Headers @{ Authorization = "Bearer $plain" }
```

## Những gì HA nhận được

| Cảm biến (entity) | Ý nghĩa |
|---|---|
| `sensor.tai_khoan_chung_so_du` | Số dư tài khoản chung (VND). Thuộc tính: `upcoming`, `limits`, `cycleStart`, `cycleEnd`, `lastSyncUtc` |
| `sensor.tai_khoan_chung_tien_vao_ky_nay`, `..._tien_ra_ky_nay`, `..._con_lai_cua_ky` | Thu, chi và chênh lệch trong kỳ ngân sách (ngày 5 đến ngày 4) |
| `sensor.ngan_sach_so_ngay_con_lai_cua_ky` | Số ngày còn lại của kỳ |
| `sensor.ngan_sach_so_han_muc_da_dung_het` | Số mục chi đã dùng 100% hạn mức trở lên |
| `sensor.xe_viec_can_lam` | Số việc xe quá hạn hoặc sắp đến hạn. Thuộc tính: `attentionText`, `pastDueCount`, `reminders` |
| `binary_sensor.xe_co_viec_qua_han` | Bật khi có việc xe quá hạn |
| `binary_sensor.tai_khoan_chung_du_lieu_cu` | Bật khi ngân hàng chưa đồng bộ hơn 2 ngày (SePay hoặc webhook lỗi) |

Tên entity do HA tự đặt từ tên cảm biến; nếu khác, xem trong **Cài đặt → Thiết bị & dịch vụ → Thực thể** rồi sửa trong file cho khớp.

Tiền "chi" trong kỳ có thể gồm phần **suy từ số dư** chứ chưa phải giao dịch đã ghi (xem mục Đối soát trong app); số đó nằm ở thuộc tính `unrecordedOut` của cảm biến tiền ra. Hạn mức chỉ tính các giao dịch đã được gắn mục chi trong app.

## Thông báo

| Khi nào | Nội dung | Gửi cho |
|---|---|---|
| 8:00 mỗi sáng, nếu có việc xe quá hạn hoặc còn ≤ 14 ngày / ≤ 500 km | Danh sách, ví dụ `2020 Honda Vision: Thay nhớt (còn 4 ngày hoặc còn 400 km)` | cả hai |
| Ngay khi có mục chi vừa chạm 100% hạn mức | Tên mục và phần trăm | cả hai |
| 20:00 hôm trước ngày có khoản theo kế hoạch ngân sách (ngày lương, ngày trả nợ) | Khoản và số tiền | cả hai |

Đổi ngưỡng nhắc xe bằng cách sửa `withinDays` và `withinKm` trong `soitho_summary_url`. Ngưỡng "khẩn cấp" của chính app (cột Urgency) vẫn theo cài đặt của LubeLogger.

Nhắc xe chỉ có tác dụng khi bạn đã tạo **nhắc nhở (Reminder)** cho xe trong app, và odometer của xe được cập nhật khi đổ xăng hoặc ghi bảo dưỡng. Nhắc theo số km chỉ chính xác khi odometer mới.

## Khắc phục sự cố

- **Cảm biến "unavailable"**: xem **Cài đặt → Hệ thống → Nhật ký**. `401` nghĩa là mã sai, đã hết hạn hoặc đã bị đăng xuất; tạo mã mới. Không kết nối được nghĩa là HA không gọi được tới địa chỉ app.
- **Số dư trống**: tài khoản chung chưa liên kết SePay hoặc ngân hàng chưa báo số dư (xem tab Ngân sách).
- **Muốn thu hồi**: bấm *Sign out* ở dòng mã trong danh sách thiết bị.
- Mã hết hạn sau 1 năm; HA sẽ báo `401`. Tạo mã mới, thay trong `secrets.yaml`, và đăng xuất mã cũ.
