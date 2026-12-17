# Git và GitHub — chuẩn dùng chung

> Đây là checklist và nguyên tắc chung. Với OnlineGame, `CONTRIBUTING.md` sở hữu branch/commit/PR conventions; `docs/WORKFLOW.md` sở hữu lifecycle; `docs/PROJECT-MANAGEMENT.md` sở hữu Issue/backlog policy. Khi khác nhau, dùng các tài liệu đó.

## Preflight trước khi sửa
1. Xác nhận đúng repository, branch hiện tại và remote.
2. Kiểm tra `git status`; giữ nguyên mọi thay đổi chưa được giao.
3. Fetch remote và xác định branch gốc mới nhất.
4. Kiểm tra branch có ahead/behind, conflict hoặc commit lạ không.
5. Đọc Issue, PR, review comment và CI liên quan.
6. Kiểm tra branch protection/ruleset nếu có quyền. Phân biệt cấu hình thực tế với điều tài liệu nói.
7. Nếu không xác minh được repo/branch/state hoặc có thay đổi không rõ nguồn gốc: dừng, báo rõ; không đoán.

## Branch
- Không làm việc trực tiếp trên default branch.
- Mỗi mục tiêu thay đổi có branch riêng, tạo từ branch gốc mới nhất đã xác minh.
- Prefix phổ biến: `feat/`, `fix/`, `docs/`, `test/`, `refactor/`, `chore/`.
- Tuân theo branch naming validator/rules riêng của repo nếu khác.
- Không tự đổi branch hoặc bỏ thay đổi hiện có.

## Issue
Tạo Issue khi công việc đủ lớn để cần phạm vi, tiêu chí nghiệm thu hoặc theo dõi độc lập. Không tạo Issue cho chỉnh sửa nhỏ, hiển nhiên.
- Tách Severity (mức độ ảnh hưởng) khỏi Priority (mức độ cần làm trước).
- Acceptance criteria phải kiểm chứng được, ưu tiên kết quả người chơi quan sát được.
- Dùng liên kết Issue/PR đúng ý nghĩa; không đóng Issue chỉ vì PR đã mở.

## Commit
- Dùng Conventional Commits nếu repo chọn quy ước này.
- Một commit nên biểu diễn một thay đổi logic độc lập.
- Không trộn feature với cleanup không liên quan.
- Không đưa file sinh ra, cache, log hoặc dependency không liên quan.
- Trước commit, xem staged diff; không stage mù toàn bộ working tree.

## PR
PR nên nêu:
- Mục tiêu/kết quả, Related Issues, scope và non-goals.
- Acceptance criteria và cách kiểm chứng.
- Verification evidence gắn với exact head SHA.
- Documentation impact, risks, limitations và phần chưa kiểm.

Chỉ bàn giao review khi diff đúng phạm vi, kiểm tra phù hợp đã chạy và CI xanh trên đúng head SHA mới nhất. Lỗi CI phải được xử lý hoặc giải thích; không che giấu bằng cách bỏ check.

## Review và sửa feedback
- Phân loại feedback: bug, yêu cầu, sở thích, đề xuất.
- Xác minh feedback với code và mục tiêu trước khi sửa.
- Sửa trong cùng PR nếu cùng mục tiêu; không tạo PR phụ chỉ để tách workflow trong prototype nếu chủ repo muốn giữ chung.
- Sau sửa, chạy lại test bị ảnh hưởng và xác nhận CI trên SHA mới.
- Không tự merge, kể cả khi CI xanh.

## Sau merge
Chỉ thực hiện khi được giao: xác minh merge commit và default branch, đối chiếu implementation với tài liệu, cập nhật status/catalog từ bằng chứng, đóng Issue khi acceptance criteria thực sự hoàn tất. Không xóa branch còn công việc.

## Bảo vệ default branch
Tài liệu không thay thế enforcement. Khi có thể, cấu hình GitHub để bắt buộc PR/status checks, chặn force-push/xóa branch, yêu cầu approval nếu phù hợp và giới hạn bypass. Nếu không có quyền hoặc gói GitHub không hỗ trợ, ghi rõ là chưa được cưỡng chế.
