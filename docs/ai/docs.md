# Tài liệu — tạo và duy trì

> Đây là chuẩn dùng chung. Với OnlineGame, dùng tên tài liệu và quy tắc trong `docs/ai/README.md`; không tạo bản Vision/Catalog/Status thứ hai.

## Bốn thứ tách bạch
Ý tưởng (Vision/GDD) · Phạm vi (Issue) · Thực tế (code đã tích hợp) · Bằng chứng (test/log).

Tài liệu không thay thế code, Issue hoặc bằng chứng. Không tạo tài liệu chỉ vì có thể tạo.

## Khi nào cần loại tài liệu nào?
| Tài liệu | Chỉ tạo khi |
|---|---|
| README.md | Luôn; hướng dẫn nhận diện repo, setup và chạy |
| AGENTS.md | Luôn; quy tắc AI của repo |
| PROJECT-STATUS.md | Có nhiều việc mở hoặc cần bàn giao trạng thái |
| Vision/GDD | Game có hướng thiết kế cần ghi lại |
| Feature Catalog | Có nhiều feature đang khám phá/theo dõi |
| Feature spec | Feature phức tạp hoặc cần hợp đồng hành vi |
| DECISIONS/ADR | Quyết định ảnh hưởng lâu dài |
| Spike | Có câu hỏi cần điều tra/timebox |
| ROADMAP | Có nhu cầu quản lý mốc/thứ tự dài hạn |

Tên file cụ thể phụ thuộc repo. Với OnlineGame, các tài liệu Vision, Feature Catalog và Status đã tồn tại; không tạo file GAME-VISION.md hoặc FEATURE-CATALOG.md trùng lặp.

## Trạng thái tài liệu
Các trạng thái dưới đây mô tả **vòng đời của tài liệu**, không phải trạng thái feature:
- Draft: đang hình thành, chưa được xác nhận.
- Accepted: nội dung/đề xuất đã được chấp nhận.
- Superseded: bị quyết định mới thay thế.
- Archived: không còn dùng nhưng giữ để tra lịch sử.

Trạng thái feature của OnlineGame chỉ được định nghĩa trong `docs/FEATURE-CATALOG.md`. Không tự tạo taxonomy trạng thái feature khác.

## Spike
Một Spike trả lời một câu hỏi: vấn đề, vì sao quan trọng, phạm vi, ngoài phạm vi, timebox và tiêu chí kết thúc. Kết thúc bằng khuyến nghị hoặc “chưa đủ bằng chứng”.

## ADR
Chỉ dùng cho quyết định lâu dài: sản phẩm, kiến trúc, ownership dữ liệu, lưu trữ, API, tương thích, bảo mật hoặc triển khai.
Cấu trúc: Context, Options, Decision, Consequences, Follow-up, Status.
Đổi quyết định bằng ADR mới thay thế; không viết lại lịch sử.

## Cập nhật tài liệu
- Cập nhật tài liệu trong cùng PR với thay đổi implementation khi có thể.
- Chỉ sửa tài liệu bị ảnh hưởng; không làm tài liệu cleanup ngoài scope.
- Sau merge, đối chiếu tài liệu với code trên main.
- Không gọi PR chưa merge là implementation; không tuyên bố feature Verified khi acceptance chưa được thực hiện.
