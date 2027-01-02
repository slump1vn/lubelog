# Thói quen tài chính chung (Tổng quan)

Bốn khối mới trên màn **Tổng quan** của web, dựa trên các thông lệ họp tiền và ngân sách cho cặp đôi.

- **Hạn mức chi tiêu**: mỗi hạng mục có hạn mức trong ngân sách hiện thanh tiến độ của kỳ (5 đến 4), số tiền còn lại và mức chi an toàn mỗi ngày. Từ 80% hiện màu vàng, từ 100% màu đỏ. Khoản chi chưa có hạng mục không được tính, nên có dòng nhắc.
- **Đến kỳ lương tới**: số dư trừ các khoản nợ đến hạn trước ngày lương, chia cho số ngày còn lại. Nếu giữ nhịp chi từ đầu kỳ mà tiền sẽ hết trước ngày lương thì có cảnh báo. Đây chỉ là ước tính: không tính hóa đơn chưa lên kế hoạch.
- **Họp tiền hằng tháng**: tóm tắt kỳ vừa kết thúc (thu, chi, hạng mục vượt), ba câu hỏi cố định và ô ghi chú chung. Ghi chú lưu theo kỳ, ai ghi và khi nào đều có.
- **Xin đồng thuận trước khi chi**: một người gửi yêu cầu (số tiền, quỹ, chi cho việc gì), người kia bấm Đồng ý hoặc Để bàn lại. Chỉ dùng cho quỹ chung, quỹ dự phòng, không cho quỹ riêng. Người gửi không tự trả lời được yêu cầu của mình.

Ghi chú họp tiền và yêu cầu chi được lưu trong bảng nhật ký ngân sách (chỉ thêm, không sửa), nên không cần thay đổi cơ sở dữ liệu. Mục "Thay đổi gần đây" trong cài đặt ngân sách vẫn chỉ hiện các thay đổi ngân sách.

Chưa có trên app điện thoại và Home Assistant: các khối này mới chỉ có ở web.

## Tiến độ trả nợ

Khối "Tiến độ trả nợ" trên Tổng quan (web và app) cho biết mỗi khoản nợ còn bao nhiêu và khi nào trả hết.

- Hai vợ chồng tự nhập **dư nợ còn lại** và **lãi suất năm** (không bắt buộc) cho từng khoản nợ trong Cài đặt → Tài chính gia đình → Nợ. Chưa nhập thì app chạy bình thường và chỉ nhắc nhập.
- Server ghi lại ngày nhập dư nợ (`BalanceAsOfUtc`). Từ ngày đó, mỗi kỳ đến hạn được coi là đã trả đúng ngày; lãi tính hằng tháng bằng lãi năm chia 12 trước khi trừ số trả. Đây là **ước tính**: nhập lại dư nợ theo sao kê của bên cho vay sẽ đặt lại về số thật.
- Nếu số trả mỗi tháng không đủ trả lãi, app báo rõ là khoản nợ sẽ không hết thay vì đưa ra ngày sai. Tối đa 600 kỳ (50 năm).
- Quy tắc nằm ở `Logic/DebtRules.cs`, có test ở `DebtRulesTests`. API: `debts` và `debtsWithoutBalance` trong `GET /api/v1/finance/dashboard`.
