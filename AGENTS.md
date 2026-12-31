# AGENTS.md

Đây là entry point AI duy nhất. Đọc file này đầu task; chỉ mở tài liệu khác khi cần.

## Nguồn sự thật
- Chủ repo quyết định gameplay, kiến trúc, acceptance và merge. AI thực hiện scope đã duyệt, kiểm chứng và báo cáo trung thực.
- Code/scene/resource trên `main` là implementation tích hợp. Issue là yêu cầu; PR/branch chưa merge là đề xuất; Vision là ý định; test/log chỉ chứng minh phần đã chạy.
- Docs lệch code: xác minh code/test. Không tự sửa ADR hoặc suy diễn quyết định owner.

## Task level
- **Small:** typo, link, đoạn docs, sửa cục bộ rõ. Chỉ đọc file này và file đích; kiểm tra link/validator liên quan.
- **Normal:** bug/feature có scope rõ. Đọc Issue/PR, source/test bị ảnh hưởng và domain doc liên quan. Lập plan ngắn; preview trước khi đổi behavior.
- **Architectural:** đổi ownership/lifecycle, API, persisted data, network protocol, dependency, scene contract hoặc quyết định khó đảo ngược. Chạy đầy đủ mục **System & Architecture Analysis** trong [WORKFLOW](docs/WORKFLOW.md): xác định yêu cầu, đánh giá các lens liên quan, phân loại Critical/Priority/Secondary, nghiên cứu và so sánh phương án, phân tích rủi ro, lập kế hoạch kiểm chứng. Đọc SYSTEM-LIFECYCLE, ADR/domain docs và history liên quan; xin owner duyệt trước khi implement.

## Canonical document routing
- Baseline/blocker/handoff: [PROJECT-STATUS](docs/PROJECT-STATUS.md).
- Feature IDs/lifecycle: [FEATURE-CATALOG](docs/FEATURE-CATALOG.md).
- Product intent: [PROJECT-VISION](docs/PROJECT-VISION.md).
- Process/planning/approval: [WORKFLOW](docs/WORKFLOW.md).
- Branch/commit/PR: [CONTRIBUTING](CONTRIBUTING.md).
- Network setup/behavior/tests: [NETWORKING](docs/NETWORKING.md).
- Ownership/lifecycle: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md).
- As-built subsystem ownership: [ARCHITECTURE-MAP](docs/ARCHITECTURE-MAP.md); Character actor boundaries and as-built responsibilities: [CHARACTER-ARCHITECTURE](docs/CHARACTER-ARCHITECTURE.md); proposed Player/Character flow contracts and Handler ownership: [PLAYER-CHARACTER-FLOW-CONTRACTS](docs/PLAYER-CHARACTER-FLOW-CONTRACTS.md); item data/runtime/world boundaries: [ITEM-ARCHITECTURE](docs/ITEM-ARCHITECTURE.md); carried-item membership, stacks and selection: [INVENTORY-ARCHITECTURE](docs/INVENTORY-ARCHITECTURE.md); Match identity, score and Economy: [MATCH-ARCHITECTURE](docs/MATCH-ARCHITECTURE.md); Room membership, reservation and Lobby projection: [ROOM-ARCHITECTURE](docs/ROOM-ARCHITECTURE.md); Mode objective logic, World objects and outcome integration: [MODE-ARCHITECTURE](docs/MODE-ARCHITECTURE.md); transport, RPC authority and replication: [NETWORK-ARCHITECTURE](docs/NETWORK-ARCHITECTURE.md).
- Cross-system prerequisites, consumers and dependency types: [DEPENDENCY-MATRIX](docs/DEPENDENCY-MATRIX.md).
- Open findings/history: [SESSION-LOG](docs/SESSION-LOG.md); [archive](docs/history/2026-12.md) chỉ đọc theo truy vấn.
- C# class responsibilities, naming and feature-folder rules: [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md). Detailed design phase and required outputs: [WORKFLOW](docs/WORKFLOW.md#5-detailed-design-and-class-boundaries).
- Godot-specific development, testing and commands: [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md), [GODOT-TESTING](docs/GODOT-TESTING.md), [VALIDATION](docs/VALIDATION.md).

## Ranh giới bắt buộc
- Kiểm tra branch, worktree, remote và HEAD thực tế; không ghi đè work chưa xác nhận. Tạo branch từ latest `main`.
- Thay đổi tài liệu có thể dùng branch `docs/<kebab-case-description>` không cần Issue; các loại branch khác phải theo định dạng có Issue ID trong CONTRIBUTING.
- Không sửa/push `main`, rewrite history, force-push hoặc tự merge.
- Xin owner duyệt trước khi đổi gameplay, ownership/architecture, public contract, persisted data, network protocol, dependency hoặc scope đáng kể. Theo Approval Matrix trong WORKFLOW.
- Không thêm abstraction/framework hoặc cleanup ngoài scope. Lỗi còn sau hai lần sửa có mục tiêu: dừng và nêu bằng chứng thiếu.
- Không đánh dấu **Verified** nếu thiếu acceptance evidence. CI/build không thay manual playtest.

## Fast execution loop

- Before adding, splitting or moving classes, apply the responsibility, ownership, encapsulation and naming rules in GODOT-DEVELOPMENT. Architectural tasks complete WORKFLOW Section 5 (Detailed Design) after analysis and before approval/implementation; Normal tasks use a proportionate design check only for affected class boundaries.
- Phân loại task trước khi đọc sâu. Small không cần plan; Normal chỉ cần outcome, scope/non-goals, acceptance và test plan ngắn, đồng thời áp dụng các lens phân tích liên quan; Architectural phải chạy đầy đủ **System & Architecture Analysis** trong WORKFLOW, so sánh phương án và xin owner approval trước khi implement.
- Đọc AGENTS một lần. Lấy các file nguồn/test/domain doc có liên quan theo nhóm; chỉ đọc đoạn cần thiết và không tải lại tài liệu/history nếu chưa có thay đổi làm thông tin cũ.
- Xác minh latest `main`, branch và PR liên quan trong một lượt preflight trước khi sửa. Chỉ kiểm tra lại khi có commit/PR mới hoặc baseline có thể đã thay đổi.
- Khi nhiều nguồn độc lập cần đọc, truy vấn song song. Ưu tiên file/đoạn cụ thể và lịch sử theo Issue, subsystem hoặc lỗi; không đọc toàn bộ archive để tìm một chi tiết.
- Gom thay đổi liên quan thành một commit/PR có thể review độc lập. Không commit từng file hoặc push nhiều lần chỉ để chia nhỏ thay đổi cùng một mục tiêu.
- Dùng `python tools/run_tests.py <mode>` theo boundary: `quick` cho docs/validator, `logic` cho logic/scene/lifecycle cục bộ, `network` cho network/session/reconnect/replication, `full` cho thay đổi rộng, không phân loại hoặc khi rủi ro yêu cầu. Với thay đổi hỗn hợp, lấy tier cao nhất. CI selector là nguồn chọn tier cho PR; không tự hạ tier.
- Nếu local toolchain không sẵn có, không mất thời gian cài đặt ngoài scope: ghi rõ local checks bị Blocked/Not run và dùng CI làm bằng chứng. Không tuyên bố test đã chạy.
- Sau push, kiểm tra CI trên đúng head SHA mới nhất. Khi thất bại, đọc log và xác định nguyên nhân trước: sửa code thì push commit sửa để CI chạy lại; chỉ rerun job thất bại khi có bằng chứng lỗi hạ tầng/tạm thời. Không rerun toàn workflow nếu job thành công không cần chạy lại.
- Không chạy lặp một tier cao hơn nếu không có thay đổi/rủi ro mới chứng minh cần thiết. Không bỏ acceptance test bắt buộc chỉ để tiết kiệm thời gian.

## Verification và handoff
Chọn test theo boundary; exact commands ở VALIDATION/GODOT-TESTING. Ghi command, commit, kết quả trung thực; bàn giao thay đổi, acceptance còn thiếu, rủi ro và bước tiếp theo.
