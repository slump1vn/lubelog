# Tích hợp Home Assistant

Home Assistant (HA) đọc từ app này để hiện dashboard tài chính của tài khoản chung, nhắc thay dầu, bảo dưỡng xe, và hiện **việc nhà** trên tablet, điện thoại. HA không sửa được gì trong app, trừ một việc duy nhất nếu bạn cho phép khi tạo mã: đánh dấu xong (và hoàn tác) việc nhà.

```
 Home Assistant (192.168.20.3) --GET, Bearer hass_…--> app (192.168.100.121:8080)
   rest sensor, 10 phút/lần          /api/v1/ha/summary   (tài chính + nhắc xe, 1 lần gọi)
   dashboard "Sói & Thỏ"             /api/v1/ha/reminders (chỉ phần xe)
   tích hợp soitho, 1 phút/lần      /api/v1/ha/tasks     (việc nhà)
   thông báo qua app HA Companion
```

Hợp đồng API: [`wwwroot/api/openapi-ha.json`](../wwwroot/api/openapi-ha.json). File cấu hình HA: thư mục [`homeassistant/`](../homeassistant/).

## Bảo mật (đọc trước)

- Mã truy cập của HA là loại **riêng, mặc định chỉ đọc**: dạng `hass_<số>.<chuỗi ngẫu nhiên>`, dài hạn (1 năm), chỉ dùng được cho `GET /api/v1/ha/*`. Nếu khi tạo bạn tích ô cho phép bấm Xong, mã dùng thêm được đúng hai lệnh `POST /api/v1/ha/tasks/{id}/complete` và `/reopen`. Mã đã tạo trước đây vẫn chỉ đọc. Với mọi đường dẫn khác (trang web, `/api/v1/finance/*`, ghi dữ liệu) nó đều bị từ chối `401`.
- Server chỉ lưu **băm SHA-256** của mã, không lưu mã. Mã hiện **một lần duy nhất** khi tạo.
- Không có số tài khoản ngân hàng trong dữ liệu trả về. Số dư, thu chi, hạn mức và nhắc xe thì có, nên **ai vào được HA đều thấy**. Hãy giữ HA sau đăng nhập mạnh, và đừng chia sẻ dashboard này cho khách.
- Mã nằm trong `secrets.yaml` của HA. Đừng dán vào chat, ảnh chụp màn hình hay git.
- Mất mã hoặc nghi lộ: web → **Tài khoản → Thiết bị đang đăng nhập** → bấm *Sign out* ở dòng "Home Assistant · …". Mã chết ngay. Đổi mật khẩu hoặc đổi quyền cũng tự đăng xuất mã.
- Mỗi người dùng tạo tối đa 5 mã cùng lúc (ví dụ HA chính và một HA thử nghiệm).
- Mã luôn hiện quyền của người tạo: nhắc xe chỉ gồm các xe người đó được xem; tài chính là của hộ gia đình.

## Cài đặt (khoảng 10 phút)

1. **Tạo mã.** Đăng nhập web, mở **Tài khoản → Thiết bị đang đăng nhập**, kéo xuống mục *Home Assistant*, bấm **Tạo mã cho Home Assistant**, sao chép mã ngay.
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
4. **Chọn người nhận thông báo**: cài tích hợp Sói & Thỏ và chọn ai là ai, xem bước 3 và 4 của mục *Việc nhà* bên dưới. Không phải sửa tên điện thoại trong file nào.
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

## Việc nhà trên tablet và điện thoại

Phần này dùng một tích hợp riêng trong `homeassistant/custom_components/soitho`, tạo danh sách việc (to-do) gốc của HA để chạm là xong. Cần HA 2026.2 trở lên và app đã có tab **Việc nhà**.

1. **Tạo mã mới**: web → **Tài khoản → Thiết bị đang đăng nhập** → tích ô *Cho phép bấm Xong việc nhà* → **Tạo mã cho Home Assistant**. Mã cũ của phần tài chính cứ để nguyên.
2. Chép thư mục `homeassistant/custom_components/soitho` vào `<config>/custom_components/soitho`, rồi **khởi động lại HA**.
3. **Cài đặt → Thiết bị & dịch vụ → Thêm tích hợp → Sói & Thỏ**. Điền địa chỉ app (ví dụ `http://192.168.100.121:8080`) và mã ở bước 1.
4. **Chọn ai là ai**: ở tích hợp Sói & Thỏ bấm **Cấu hình**, chọn người dùng HA cho từng người trong app. Chép `homeassistant/packages/soitho_viec_nha.yaml` vào `<config>/packages/`, không cần sửa gì.
   - Mỗi người cần **một người dùng HA riêng** (Cài đặt → Con người) và đăng nhập app *Home Assistant Companion* bằng người dùng đó.
   - Đổi điện thoại: đăng nhập trên máy mới bằng người dùng cũ là xong. Xóa máy cũ ở Cài đặt → Thiết bị & dịch vụ → Mobile App để nó không nhận nữa.
   - Một người có nhiều máy thì máy nào cũng nhận. Nút **Xong** bấm ở máy nào cũng được.
5. Chép lại `homeassistant/dashboards/soitho.yaml` (có thêm trang **Việc nhà**), kiểm tra cấu hình, rồi khởi động lại HA.
6. Mỗi người muốn HA nhắc đúng giờ thì vào web hoặc app Sói & Thỏ, tab **Việc nhà → Nhắc việc của tôi**, chọn **Home Assistant**. Mặc định là app. iPhone nên chọn Home Assistant.
7. Trên tablet, mở `/lovelace-soitho/viec-nha`. Chạm một việc để xong, chạm lại để hoàn tác. Thêm và sửa việc thì làm trên web hoặc app.

| Thực thể | Ý nghĩa |
|---|---|
| `todo.soitho_viec_chung` | Tất cả việc, kể cả việc vừa xong hôm nay |
| `todo.soitho_viec_cua_<tên>` | Việc của từng người, gồm cả việc chung cho cả hai |
| `todo.soitho_qua_han`, `todo.soitho_hom_nay`, `todo.soitho_bay_ngay_toi` | Chia theo hạn, dùng cho trang tablet |
| `sensor.soitho_viec_hom_nay` | Số việc hôm nay. Thuộc tính `digest`: tóm tắt cho từng người |
| `sensor.soitho_viec_qua_han` | Số việc quá hạn |
| `sensor.soitho_nhac_tiep_theo` | Lần nhắc tiếp theo HA sẽ gửi |

| Khi nào | Nội dung | Gửi cho |
|---|---|---|
| 7:00 mỗi sáng, nếu có việc | Việc hôm nay và quá hạn | từng người, chỉ việc của mình |
| Đúng giờ nhắc | Tên việc, hạn, nút **Xong** | người làm đã chọn nhắc qua HA |
| Trong vòng 1 phút sau khi có việc mới | Tên việc, hạn | người được giao, trừ người tạo |

- Việc tích *Không hiện trên Home Assistant* không bao giờ gửi sang HA. Hãy dùng ô này cho việc riêng tư, vì ai đứng trước tablet cũng đọc được danh sách.
- Việc bấm xong từ tablet hoặc từ nút thông báo được ghi là "Home Assistant" trong danh sách đã xong, vì HA không biết ai bấm.
- HA tắt đúng lúc cần nhắc: nếu bật lại trong vòng 1 giờ thì vẫn nhắc bù.
- Gửi thông báo từ automation của bạn: hành động `soitho.notify_member` (`member` là tên trong app, bỏ trống là cả nhà; `title`, `message`, `data`).
- Tự viết automation: sự kiện `soitho_task_reminder` (`uid`, `title`, `text`, `members`), `soitho_task_assigned` (thêm `created_by`, `due`), và hành động `soitho.complete_task`.
- Chạy test của tích hợp: xem các lệnh cài trong `.github/workflows/homeassistant.yml`, rồi `cd homeassistant && pytest`.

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
| Ngay khi một người gửi "Xin chi" từ 1 triệu trở lên (quỹ chung) | `🙋 Sói xin chi 1.500.000 ₫`, kèm mục đích và quỹ | chỉ người cần trả lời (người kia); trả lời trong app, tab Tổng quan → Xin chi |

Đổi ngưỡng nhắc xe bằng cách sửa `withinDays` và `withinKm` trong `soitho_summary_url`. Ngưỡng "khẩn cấp" của chính app (cột Urgency) vẫn theo cài đặt của LubeLogger.

Nhắc xe chỉ có tác dụng khi bạn đã tạo **nhắc nhở (Reminder)** cho xe trong app, và odometer của xe được cập nhật khi đổ xăng hoặc ghi bảo dưỡng. Nhắc theo số km chỉ chính xác khi odometer mới.

## Khắc phục sự cố

- **Cảm biến "unavailable"**: xem **Cài đặt → Hệ thống → Nhật ký**. `401` nghĩa là mã sai, đã hết hạn hoặc đã bị đăng xuất; tạo mã mới. Không kết nối được nghĩa là HA không gọi được tới địa chỉ app.
- **Số dư trống**: tài khoản chung chưa liên kết SePay hoặc ngân hàng chưa báo số dư (xem tab Ngân sách).
- **Chạm việc nhà mà không đánh dấu được**: mã đang dùng chỉ đọc. Tạo mã mới có tích ô cho phép, rồi vào tích hợp Sói & Thỏ → ⋮ → **Cấu hình lại**.
- **Muốn thu hồi**: bấm *Sign out* ở dòng mã trong danh sách thiết bị.
- Mã hết hạn sau 1 năm; HA sẽ báo `401`. Tạo mã mới, thay trong `secrets.yaml`, và đăng xuất mã cũ.
