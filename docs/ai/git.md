# Git và GitHub — quy trình

## Preflight trước khi sửa
1. Xác nhận đúng repository, branch hiện tại và remote.
2. Kiểm tra `git status`; giữ nguyên mọi thay đổi chưa được giao.
3. Fetch remote và xác định branch gốc mới nhất.
4. Kiểm tra branch có ahead/behind, conflict hoặc commit lạ không.
5. Đọc Issue, PR, review comment và CI liên quan.
6. Kiểm tra branch protection/ruleset nếu có quyền. Phân biệt cấu hình thực tế với điều tài liệu nói.
7. Nếu không xác minh được repo/branch/state hoặc có thay đổi không rõ nguồn gốc: dừng, báo rõ; không đoán.

## Branch
- Không làm việc trực tiếp trên `main`.
- Mỗi mục tiêu thay đổi có branch riêng, tạo từ branch gốc mới nhất đã xác minh.
- Mặc định lowercase kebab-case với prefix `feat/`, `fix/`, `docs/`, `test/`, `refactor/`, `chore/`.
- Tuân theo naming validator/rules riêng của repo nếu khác.
- Không tự đổi branch hoặc bỏ thay đổi hiện có.

## Issue
Tạo Issue khi công việc đủ lớn để cần phạm vi, tiêu chí nghiệm thu hoặc theo dõi độc lập. Không tạo Issue cho chỉnh sửa nhỏ, hiển nhiên.
Loại có thể dùng: Epic, Feature, Task, Bug, Spike, QA, Product Decision.
- Severity = mức độ ảnh hưởng; Priority = mức độ cần làm trước. Không đánh đồng hai khái niệm.
- Acceptance criteria phải kiểm chứng được, ưu tiên kết quả người chơi quan sát được.
- Liên kết PR bằng `Closes #N`, `Part of #N`, `Related to #N` đúng ý nghĩa.

## Commit
- Dùng Conventional Commits: `<type>(<scope>): <imperative summary>`.
- Một commit nên biểu diễn một thay đổi logic độc lập.
- Không trộn feature với cleanup không liên quan.
- Không đưa file sinh ra, cache, log hoặc dependency không liên quan.
- Trước commit, xem staged diff; không stage mù toàn bộ working tree.

## PR
PR phải nêu:
- Summary và mục tiêu người chơi.
- Related Issues.
- Scope và non-goals.
- Acceptance criteria.
- Verification evidence: SHA, lệnh, kết quả.
- Documentation impact.
- Risks, limitations và phần chưa kiểm.
- Reviewer focus.

Chỉ bàn giao review khi:
- Diff đúng phạm vi, không có thay đổi ngoài ý muốn.
- Acceptance criteria đã được kiểm.
- Test/build/validator liên quan đã chạy.
- CI xanh trên đúng head SHA mới nhất.
- Lỗi CI đã được xử lý hoặc giải thích rõ; không che giấu bằng cách bỏ check.
- Phần cần chủ repo chơi thử được liệt kê.

## Review và sửa feedback
- Phân loại feedback: bug, yêu cầu, sở thích, đề xuất.
- Xác minh feedback với code và mục tiêu trước khi sửa.
- Sửa trong cùng PR nếu cùng mục tiêu; không tạo PR phụ chỉ để tách workflow trong prototype nếu chủ repo muốn giữ chung.
- Sau sửa, chạy lại test bị ảnh hưởng và xác nhận CI trên SHA mới.
- Không tự merge, kể cả khi CI xanh.

## Sau merge (chỉ khi được giao)
1. Xác minh merge commit và trạng thái `main`.
2. Đối chiếu implementation với tài liệu.
3. Cập nhật status/feature state nếu repo có quản lý chúng.
4. Đóng Issue chỉ khi acceptance criteria thực sự hoàn tất.
5. Xóa branch chỉ khi an toàn và được phép; không xóa branch còn công việc.

## Bảo vệ main
Tài liệu không thay thế enforcement. Khi có thể, cấu hình GitHub để:
- Bắt buộc PR.
- Bắt buộc status checks cần thiết.
- Chặn force-push và xóa branch.
- Yêu cầu approval nếu mô hình cộng tác cần.
- Giới hạn bypass phù hợp.
Nếu không có quyền hoặc gói GitHub không hỗ trợ, ghi rõ là chưa được cưỡng chế. Không tuyên bố `main` được bảo vệ chỉ vì có hướng dẫn.
