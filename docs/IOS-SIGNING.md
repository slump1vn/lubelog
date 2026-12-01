# Build và ký file IPA cho iPhone

Workflow `.github/workflows/ios-ipa.yml` chạy trên máy macOS của GitHub Actions (không cần Mac riêng).

## 1. IPA chưa ký (luôn có)

Actions → **iOS IPA (Flutter)** → *Run workflow* (để `sign` tắt). Kết quả: artifact `soitho-ios-unsigned-N`.
File này **không cài được** lên iPhone; nó là đầu vào để ký lại (bước 2, hoặc Sideloadly/AltStore trên Windows).

## 1b. Cài IPA chưa ký bằng Sideloadly (Apple ID miễn phí, trên Windows)

1. Cài iTunes và iCloud bản tải từ apple.com (không dùng bản Microsoft Store), rồi cài [Sideloadly](https://sideloadly.io).
2. Tải artifact `soitho-ios-unsigned-N` từ trang Actions, giải nén ra `soitho-unsigned.ipa`.
3. Cắm iPhone bằng cáp, mở khoá, bấm *Tin cậy máy tính này*.
4. Trong Sideloadly: kéo file IPA vào, nhập Apple ID. Mở *Advanced options* → *Bundle ID*, đổi thành ID riêng cho từng người,
   ví dụ `vn.digifusion.soitho.soi` (chồng) và `vn.digifusion.soitho.tho` (vợ). Một bundle ID chỉ đăng ký được cho một Apple ID,
   và giữ `vn.digifusion.soitho` gốc cho tài khoản Apple Developer sau này.
5. Bấm *Start*. Lần đầu iPhone sẽ báo chưa tin cậy nhà phát triển:
   - *Cài đặt → Quyền riêng tư & Bảo mật → Chế độ nhà phát triển* → bật, máy khởi động lại.
   - *Cài đặt → Cài đặt chung → VPN & Quản lý thiết bị* → chọn Apple ID của mình → *Tin cậy*.
6. App hết hạn sau 7 ngày. Bật *Auto-refresh* trong Sideloadly (máy tính và iPhone cùng Wi-Fi) để nó tự ký lại; dữ liệu trong app không mất.

Mỗi người ký bằng Apple ID của chính mình trên iPhone của mình. Apple ID miễn phí không có push và widget; app hiện tại không cần.

## 2. IPA đã ký (Ad Hoc / Development)

Cần 4 secret trong *Settings → Secrets and variables → Actions*:

| Secret | Nội dung |
| --- | --- |
| `IOS_CERT_P12_BASE64` | `.p12` (chứng chỉ + khoá riêng), mã hoá base64 |
| `IOS_CERT_PASSWORD` | mật khẩu của `.p12` |
| `IOS_PROFILE_BASE64` | `.mobileprovision` (Ad Hoc hoặc Development) đã chứa UDID các iPhone, base64 |
| `IOS_BUNDLE_ID` | bundle ID mà profile được tạo cho, ví dụ `vn.digifusion.soitho.adhoc` |

Trên Windows (PowerShell), tạo base64:

```powershell
[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.p12")) | Set-Clipboard
```

Chạy workflow với `sign` bật. Artifact `soitho-ios-signed-N` cài được trên các iPhone có UDID trong profile.

Lưu ý:

- Không ký bằng chứng chỉ **Enterprise** (In-House): Apple chỉ cho phân phối trong nội bộ nhân viên.
- Nếu dùng tài khoản của công ty, hãy dùng bundle ID riêng (ví dụ `...soitho.adhoc`) để giữ `vn.digifusion.soitho` cho tài khoản Apple Developer của gia đình sau này.
- Repo đang công khai, nên artifact chỉ giữ 3 ngày. Không bao giờ commit `.p12` hay `.mobileprovision`.
- Cài IPA từ Windows: Sideloadly (USB), hoặc trang cài đặt OTA (`itms-services://`) qua HTTPS.
