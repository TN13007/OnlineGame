# Tài liệu — tạo và duy trì

## Bốn thứ tách bạch
Ý tưởng (Vision/GDD) · Phạm vi (Issue) · Thực tế (code đã tích hợp) · Bằng chứng (test/log).

Tài liệu không thay thế code, Issue hoặc bằng chứng. Không tạo tài liệu chỉ vì có thể tạo.

## Khi nào cần loại tài liệu nào?
| Tài liệu | Chỉ tạo khi |
|---|---|
| README.md | Luôn; hướng dẫn nhận diện repo, setup và chạy |
| AGENTS.md | Luôn; quy tắc AI của repo |
| PROJECT-STATUS.md | Có nhiều việc mở hoặc cần bàn giao trạng thái |
| GAME-VISION.md | Game có hướng thiết kế cần ghi lại |
| FEATURE-CATALOG.md | Nhiều feature đang khám phá/theo dõi |
| Feature spec | Feature phức tạp hoặc cần hợp đồng hành vi |
| DECISIONS/ADR | Quyết định ảnh hưởng lâu dài |
| Spike | Có câu hỏi cần điều tra/timebox |
| ROADMAP | Có nhu cầu quản lý mốc/thứ tự dài hạn |

Không có trong bảng thì không tạo trừ khi có lý do cụ thể.

## Trạng thái tài liệu
- Draft: đang hình thành, chưa được xác nhận.
- Accepted: quyết định thiết kế đã được chấp nhận.
- Implemented: code đã tích hợp và có bằng chứng.
- Superseded: bị quyết định mới thay thế.
- Archived: không còn dùng nhưng giữ để tra lịch sử.

Không để tài liệu cũ tiếp tục được hiểu là quy định hiện hành.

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
- Trạng thái feature chỉ là Implemented khi phần tương ứng đã merge và có bằng chứng.
