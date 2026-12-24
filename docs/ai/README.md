# Workflow Kit — bản đồ tài liệu OnlineGame

Bộ tài liệu trong `docs/ai/` là **chuẩn dùng chung và hướng dẫn tham khảo**. Nó không tạo một quy trình hoặc nguồn quy định thứ hai bên cạnh tài liệu hiện có của OnlineGame.

## Thứ tự ưu tiên khi có khác biệt

1. Yêu cầu trực tiếp và quyết định đã được chủ repo duyệt.
2. Quy định cụ thể của OnlineGame trong tài liệu canonical bên dưới.
3. Chuẩn dùng chung trong `AGENTS.md` và các file còn lại của `docs/ai/`.

`docs/WORKFLOW.md` là quy trình end-to-end duy nhất. Các tài liệu chuyên biệt bổ sung chi tiết theo chủ đề; chúng không thay thế hay viết lại workflow.

## Bản đồ chủ đề

| Chủ đề | Chuẩn dùng chung | Nguồn canonical của OnlineGame |
|---|---|---|
| Quy trình từ bắt đầu đến merge | `AGENTS.md` | `docs/WORKFLOW.md` |
| Branch, commit, PR | `git.md` | `CONTRIBUTING.md`; lifecycle công việc trong `docs/WORKFLOW.md` |
| Issue, Epic, priority, backlog | `planning.md`, `git.md` | `docs/PROJECT-MANAGEMENT.md` |
| Vision, feature, player journey, feature state | `planning.md` | `docs/PROJECT-VISION.md`, `docs/FEATURE-CATALOG.md` |
| Godot, C#, scene, resource, ownership | `godot.md` | `docs/GODOT-DEVELOPMENT.md` |
| Thiết kế system / composition | — | Mẫu: `docs/templates/system-design.md`, `docs/templates/system-composition.md`; hướng dẫn ngắn: `docs/ARCHITECTURE-MAP.md` |
| Bằng chứng implementation và inventory hệ thống hiện có | — | `docs/ARCHITECTURE-INVENTORY.md` (chỉ tra cứu theo subsystem liên quan) |
| Ownership, dependency và thứ tự startup/shutdown | — | `docs/SYSTEM-LIFECYCLE.md`; mẫu: `docs/templates/system-lifecycle.md` |
| Lỗi, kết quả test/playtest, quyết định và việc còn mở giữa các phiên | — | `docs/SESSION-LOG.md` |
| Test strategy và manual playtest | `verify.md` | `docs/GODOT-TESTING.md` |
| Lệnh validator, test, import, build, CI | `verify.md` | `docs/VALIDATION.md` |
| Evidence, Ready/Done, review classifications | `verify.md` | `docs/QUALITY-GATES.md` |
| Asset provenance và license | `release.md` | `docs/ASSET-PIPELINE.md` |
| Export và phát hành | `release.md` | `docs/RELEASE.md` |
| Quy tắc tạo/cập nhật tài liệu, ADR, Spike | `docs.md` | `docs/WORKFLOW.md` và cấu trúc tài liệu hiện có |

## Quy tắc dùng

- Nếu chuẩn chung khác branch naming, command, version, ownership hay acceptance rule của OnlineGame, dùng tài liệu canonical của OnlineGame.
- Không copy cùng một checklist hoặc định nghĩa sang nhiều file. Sửa ở đúng nguồn sở hữu, các file khác chỉ liên kết.
- Đọc các finding hiện hành trong `docs/SESSION-LOG.md` khi task chạm subsystem liên quan; chỉ tra `docs/history/` theo Issue, lỗi, commit hoặc subsystem khi cần. Cập nhật log trong cùng phiên khi có lỗi, thất bại, kết quả playtest, quyết định hoặc việc chưa giải quyết mới.
- Tài liệu `docs/ai/` không tự chứng minh CI, ruleset, validator hay test đang tồn tại/chạy.
- Khi thêm tài liệu hoặc quy tắc mới, cập nhật bảng này nếu nó làm thay đổi nơi tra cứu.
