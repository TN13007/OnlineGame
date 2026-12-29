# AGENTS.md

Đây là entry point AI duy nhất. Đọc file này đầu task; chỉ mở tài liệu khác khi cần.

## Nguồn sự thật
- Chủ repo quyết định gameplay, kiến trúc, acceptance và merge. AI thực hiện scope đã duyệt, kiểm chứng và báo cáo trung thực.
- Code/scene/resource trên `main` là implementation tích hợp. Issue là yêu cầu; PR/branch chưa merge là đề xuất; Vision là ý định; test/log chỉ chứng minh phần đã chạy.
- Docs lệch code: xác minh code/test. Không tự sửa ADR hoặc suy diễn quyết định owner.

## Task level
- **Small:** typo, link, đoạn docs, sửa cục bộ rõ. Chỉ đọc file này và file đích; kiểm tra link/validator liên quan.
- **Normal:** bug/feature có scope rõ. Đọc Issue/PR, source/test bị ảnh hưởng và domain doc liên quan. Lập plan ngắn; preview trước khi đổi behavior.
- **Architectural:** đổi ownership/lifecycle, API, persisted data, network protocol, dependency, scene contract hoặc quyết định khó đảo ngược. Đọc WORKFLOW, SYSTEM-LIFECYCLE, ADR/domain docs và history liên quan; xin owner duyệt trước khi implement.

## Canonical document routing
- Baseline/blocker/handoff: [PROJECT-STATUS](docs/PROJECT-STATUS.md).
- Feature IDs/lifecycle: [FEATURE-CATALOG](docs/FEATURE-CATALOG.md).
- Product intent: [PROJECT-VISION](docs/PROJECT-VISION.md).
- Process/planning/approval: [WORKFLOW](docs/WORKFLOW.md).
- Branch/commit/PR: [CONTRIBUTING](CONTRIBUTING.md).
- Network setup/behavior/tests: [NETWORKING](docs/NETWORKING.md).
- Ownership/lifecycle: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md).
- As-built subsystem ownership: [ARCHITECTURE-MAP](docs/ARCHITECTURE-MAP.md); Player actor boundaries and as-built responsibilities: [PLAYER-ARCHITECTURE](docs/PLAYER-ARCHITECTURE.md); proposed Player-facing flow contracts and Handler ownership: [PLAYER-FLOW-CONTRACTS](docs/PLAYER-FLOW-CONTRACTS.md); item data/runtime/world boundaries: [ITEM-ARCHITECTURE](docs/ITEM-ARCHITECTURE.md); carried-item membership, stacks and selection: [INVENTORY-ARCHITECTURE](docs/INVENTORY-ARCHITECTURE.md); Match identity, score and Economy: [MATCH-ARCHITECTURE](docs/MATCH-ARCHITECTURE.md); Room membership, reservation and Lobby projection: [ROOM-ARCHITECTURE](docs/ROOM-ARCHITECTURE.md); Mode objective logic, World objects and outcome integration: [MODE-ARCHITECTURE](docs/MODE-ARCHITECTURE.md); transport, RPC authority and replication: [NETWORK-ARCHITECTURE](docs/NETWORK-ARCHITECTURE.md).
- Cross-system prerequisites, consumers and dependency types: [DEPENDENCY-MATRIX](docs/DEPENDENCY-MATRIX.md).
- Open findings/history: [SESSION-LOG](docs/SESSION-LOG.md); [archive](docs/history/2026-12.md) chỉ đọc theo truy vấn.
- Godot/C#, testing, commands: [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md), [GODOT-TESTING](docs/GODOT-TESTING.md), [VALIDATION](docs/VALIDATION.md).

## Ranh giới bắt buộc
- Kiểm tra branch, worktree, remote và HEAD thực tế; không ghi đè work chưa xác nhận. Tạo branch từ latest `main`.
- Thay đổi tài liệu có thể dùng branch `docs/<kebab-case-description>` không cần Issue; các loại branch khác phải theo định dạng có Issue ID trong CONTRIBUTING.
- Không sửa/push `main`, rewrite history, force-push hoặc tự merge.
- Xin owner duyệt trước khi đổi gameplay, ownership/architecture, public contract, persisted data, network protocol, dependency hoặc scope đáng kể. Theo Approval Matrix trong WORKFLOW.
- Không thêm abstraction/framework hoặc cleanup ngoài scope. Lỗi còn sau hai lần sửa có mục tiêu: dừng và nêu bằng chứng thiếu.
- Không đánh dấu **Verified** nếu thiếu acceptance evidence. CI/build không thay manual playtest.

## Verification và handoff
Chọn test theo boundary; exact commands ở VALIDATION/GODOT-TESTING. Ghi command, commit, kết quả trung thực; bàn giao thay đổi, acceptance còn thiếu, rủi ro và bước tiếp theo.
