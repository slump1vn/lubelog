# Build và ký file IPA cho iPhone

Workflow `.github/workflows/ios-ipa.yml` chạy trên máy macOS của GitHub Actions (không cần Mac riêng).

## 1. IPA chưa ký (luôn có)

Actions → **iOS IPA (Flutter)** → *Run workflow* (để `sign` tắt). Kết quả: artifact `soitho-ios-unsigned-N`.
File này **không cài được** lên iPhone; nó là đầu vào để ký lại (bước 2, hoặc Sideloadly/AltStore trên Windows).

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
