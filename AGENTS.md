# AGENTS.md

Đây là entry point AI duy nhất của repo. Đọc file này đúng một lần ở đầu task. Sau đó điều hướng đến đúng nguồn theo bảng bên dưới; không đọc hàng loạt tài liệu chỉ vì chúng được liệt kê.

## 1. Nguồn sự thật và quyền quyết định

- Chủ repo quyết định gameplay, kiến trúc, acceptance và merge. AI chỉ triển khai scope đã được duyệt.
- Code, scene và resource trên `main` là implementation tích hợp. Issue mô tả yêu cầu; PR/branch chưa merge là đề xuất; Vision là ý định sản phẩm.
- Khi docs lệch code, kiểm tra source, scene và test liên quan. Không tự sửa ADR hoặc suy diễn quyết định chưa được owner xác nhận.
- Test/log chỉ chứng minh đúng kịch bản đã chạy; CI xanh không thay thế manual playtest.
- Không tuyên bố đã đọc, sửa, chạy hoặc xác minh thứ không có bằng chứng.

## 2. Phân loại task trước khi đọc sâu

| Mức | Ví dụ | Đọc bắt buộc |
|---|---|---|
| **Small** | Typo, link, một đoạn docs, sửa cục bộ hiển nhiên | File đích và validator liên quan. Không đọc Issue/domain docs nếu không cần. |
| **Normal** | Bug/feature có scope rõ trong boundary hiện hữu | Issue/PR liên quan, source/test bị ảnh hưởng và **một domain doc chính** theo mục 3. Chỉ đọc thêm khi dependency thực sự đi qua boundary khác. |
| **Architectural** | Đổi ownership, lifecycle, dependency, API, data flow, scene contract, persisted data hoặc network protocol | Theo đầy đủ phase ở mục 4. Chọn docs theo mục 3; không đọc toàn bộ docs/history. |

Trước khi sửa: xác minh latest `main`, branch, PR liên quan và trạng thái worktree/remote thực tế. Không ghi đè work chưa xác nhận.

## 3. Bảng điều hướng tài liệu

Chọn dòng khớp trực tiếp với câu hỏi/task. Đọc tài liệu đầu tiên trước; chỉ đọc cột “Mở thêm khi” nếu có điều kiện tương ứng.

| Task / câu hỏi | Đọc trước | Mở thêm khi |
|---|---|---|
| Bản đồ subsystem, Main điều phối gì, luồng xuyên hệ thống | [ARCHITECTURE-MAP](docs/ARCHITECTURE-MAP.md) | Mối phụ thuộc đi qua nhiều subsystem: [DEPENDENCY-MATRIX](docs/DEPENDENCY-MATRIX.md). Có thay đổi lifecycle: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md). |
| Character actor, composition và boundary Player/Character/Avatar | [CHARACTER-ARCHITECTURE](docs/CHARACTER-ARCHITECTURE.md) | Thiết kế flow/Handler đang được đề xuất: [PLAYER-CHARACTER-FLOW-CONTRACTS](docs/PLAYER-CHARACTER-FLOW-CONTRACTS.md). Đây là proposal, phải đối chiếu code hiện tại. |
| Inventory membership, slot, stack, selection | [INVENTORY-ARCHITECTURE](docs/INVENTORY-ARCHITECTURE.md) | Item definition/runtime/world behavior: [ITEM-ARCHITECTURE](docs/ITEM-ARCHITECTURE.md). |
| Item definition, runtime, usable item và world object | [ITEM-ARCHITECTURE](docs/ITEM-ARCHITECTURE.md) | Inventory ownership/slot/stack: [INVENTORY-ARCHITECTURE](docs/INVENTORY-ARCHITECTURE.md). |
| Match identity, score, side rotation, Economy | [MATCH-ARCHITECTURE](docs/MATCH-ARCHITECTURE.md) | Round/Match lifecycle hoặc cross-system dependency: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md), [DEPENDENCY-MATRIX](docs/DEPENDENCY-MATRIX.md). |
| Room, lobby, reservation, reconnect | [ROOM-ARCHITECTURE](docs/ROOM-ARCHITECTURE.md) | Trình tự startup/shutdown/reconnect rộng hơn: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md). |
| Mode objective, Bomb, kết quả mode | [MODE-ARCHITECTURE](docs/MODE-ARCHITECTURE.md) | Match/Round integration hoặc dependency xuyên subsystem: [ARCHITECTURE-MAP](docs/ARCHITECTURE-MAP.md), [DEPENDENCY-MATRIX](docs/DEPENDENCY-MATRIX.md). |
| RPC authority, replication, network adapter và protocol | [NETWORK-ARCHITECTURE](docs/NETWORK-ARCHITECTURE.md) | Cách chạy host/client, cấu hình và network test: [NETWORKING](docs/NETWORKING.md). |
| C# style, naming, class responsibility, encapsulation, folder/scene convention | Phần liên quan trong [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md) | Quyết định class boundary mới: [WORKFLOW – Detailed Design](docs/WORKFLOW.md#5-detailed-design-and-class-boundaries). |
| Lifecycle, reset, disconnect, reconnect, teardown, late callback | [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md) | Domain doc của subsystem sở hữu đối tượng/state đang xét. |
| Test strategy, manual acceptance, multiplayer scenario | [GODOT-TESTING](docs/GODOT-TESTING.md) | Lệnh kiểm tra cụ thể: [VALIDATION](docs/VALIDATION.md). |
| Task level, analysis, detailed design, approval, implementation, handoff | Phần tương ứng trong [WORKFLOW](docs/WORKFLOW.md) | Không đọc toàn bộ workflow cho task Small. |
| Branch, commit, PR | [CONTRIBUTING](CONTRIBUTING.md) | Chỉ đọc khi tạo branch/commit/PR hoặc cần quy tắc review. |
| Baseline, blocker, trạng thái bàn giao | [PROJECT-STATUS](docs/PROJECT-STATUS.md) | Chỉ mở khi task phụ thuộc trạng thái hiện tại hoặc cần cập nhật handoff. |
| Product intent, feature ID hoặc feature status | [PROJECT-VISION](docs/PROJECT-VISION.md) hoặc [FEATURE-CATALOG](docs/FEATURE-CATALOG.md) | Chỉ mở file tương ứng với điều chưa rõ; không đọc cả hai mặc định. |
| Project planning, Issue/Epic, priority và backlog | [PROJECT-MANAGEMENT](docs/PROJECT-MANAGEMENT.md) | Vision/Catalog khi cần xác định intent hoặc feature state. |
| Audit architecture hoặc ưu tiên refactor | [ARCHITECTURE-AUDIT-MATRIX](docs/ARCHITECTURE-AUDIT-MATRIX.md) | [SUBSYSTEM-ARCHITECTURE-REVIEW](docs/SUBSYSTEM-ARCHITECTURE-REVIEW.md) và domain docs liên quan. Audit/review là đánh giá baseline, không tự động là target architecture. |
| Tạo product brief hoặc implementation brief | [PRODUCT-BRIEF-TEMPLATE](docs/PRODUCT-BRIEF-TEMPLATE.md) hoặc [IMPLEMENTATION-BRIEF-TEMPLATE](docs/IMPLEMENTATION-BRIEF-TEMPLATE.md) | WORKFLOW §4/§5 và domain docs; chỉ dùng template tương ứng, không tạo cả hai mặc định. |
| Map authoring, Bomb Site, spawn marker hoặc map Vision setup | [MAP-AUTHORING](docs/MAP-AUTHORING.md) | [MODE-ARCHITECTURE](docs/MODE-ARCHITECTURE.md) khi thay runtime behavior/ownership. |
| Thêm/sửa asset, import, provenance hoặc license | [ASSET-PIPELINE](docs/ASSET-PIPELINE.md) | [RELEASE](docs/RELEASE.md) khi đóng gói/phát hành. |
| Export, versioning, packaging hoặc release | [RELEASE](docs/RELEASE.md) | [VALIDATION](docs/VALIDATION.md) cho command và [QUALITY-GATES](docs/QUALITY-GATES.md) cho evidence/Done. |
| Weapon/economy balance simulation | [BALANCE-SIMULATION](docs/BALANCE-SIMULATION.md) | Domain docs tương ứng để xác nhận implementation; simulation không thay gameplay acceptance. |
| Vision prototype cụ thể | [VISION-PROTOTYPE](docs/VISION-PROTOTYPE.md) | [CHARACTER-ARCHITECTURE](docs/CHARACTER-ARCHITECTURE.md) hoặc [NETWORK-ARCHITECTURE](docs/NETWORK-ARCHITECTURE.md) nếu đụng production boundary. |
| Tạo/cập nhật ADR | [Decision Records](docs/decisions/README.md) và đúng ADR liên quan | Chỉ tạo ADR cho quyết định dài hạn; không đọc mọi ADR mặc định. |
| Hướng dẫn AI dùng chung ngoài quy tắc riêng của repo | [docs/ai/README](docs/ai/README.md) | Chỉ mở một topic page trong `docs/ai/` khi cần; docs/ai là workflow kit tham khảo, không phải entry point hay nguồn canonical thứ hai.
| Finding hiện tại hoặc quyết định cũ | [SESSION-LOG](docs/SESSION-LOG.md) | Archive [docs/history](docs/history/) chỉ đọc theo Issue, subsystem, commit hoặc lỗi cụ thể. |

### Quy tắc đọc

1. Đọc **một nguồn chính** trước: domain doc cho feature, Architecture Map cho câu hỏi tổng thể, System Lifecycle cho lifecycle.
2. Đối chiếu source/test/scene cụ thể để xác nhận implementation. Nếu câu hỏi là “đang chạy thế nào”, không dùng proposed docs thay source.
3. Chỉ mở tài liệu thứ hai khi phát hiện dependency hoặc câu hỏi thực sự vượt boundary đầu tiên. Dùng Dependency Matrix cho quan hệ xuyên subsystem, không dùng nó thay domain doc.
4. Đọc theo heading/đoạn cần thiết, không mặc định tải toàn bộ file. Tìm đúng symbol/flow trước khi đọc rộng.
5. Dừng khi đã có đủ bằng chứng cho câu hỏi, thay đổi và acceptance. Không đọc lại docs/history đã có trong context nếu không có thay đổi baseline.
6. Không dùng SESSION-LOG/archive như source hiện hành; đó là bằng chứng lịch sử hoặc finding cần xác minh lại.

## 4. Điều hướng theo phase của workflow

| Phase | Mục tiêu | Nguồn cần đọc / đầu ra |
|---|---|---|
| **Context Check** | Xác định yêu cầu, scope, baseline, Issue/PR và source liên quan | AGENTS + task/Issue/PR + bảng điều hướng mục 3. |
| **System & Architecture Analysis** | Hiểu vấn đề, nghiên cứu, so sánh hướng giải quyết và rủi ro | [WORKFLOW §4](docs/WORKFLOW.md#4-system-architecture-analysis). Bắt buộc đầy đủ cho Architectural; Normal chỉ áp dụng lens liên quan. Đầu ra là vấn đề, evidence, ưu tiên, phương án và hướng được đề xuất; chưa thiết kế chi tiết từng class. |
| **Detailed Design** | Chuyển hướng đã chọn thành class/contract/dependency/lifecycle cụ thể | [WORKFLOW §5](docs/WORKFLOW.md#5-detailed-design-and-class-boundaries) và phần liên quan trong GODOT-DEVELOPMENT. Architectural phải có class map, state owner, dependency, flow, lifecycle, failure và validation. Normal dùng checklist tương ứng khi đổi class boundary. |
| **Owner Approval** | Duyệt thay đổi cần quyền quyết định của chủ repo | [WORKFLOW §6](docs/WORKFLOW.md#6-approval-matrix). Không implement thay đổi cần duyệt trước khi được chấp thuận. |
| **Implementation** | Thực hiện đúng thiết kế/scope đã duyệt | [WORKFLOW §7](docs/WORKFLOW.md#7-branch-and-implementation) và CONTRIBUTING. Không tự mở rộng cleanup hoặc abstraction. |
| **Verification** | Chứng minh acceptance và boundary không bị hỏng | [WORKFLOW §8](docs/WORKFLOW.md#8-verification), GODOT-TESTING và VALIDATION theo phạm vi. |
| **Handoff / PR** | Báo thay đổi, evidence, giới hạn và việc còn lại | [WORKFLOW §9](docs/WORKFLOW.md#9-reflection-handoff-and-pr). Chỉ cập nhật PROJECT-STATUS/SESSION-LOG khi loại thông tin đó thực sự thay đổi. |

Analysis chọn **hướng giải quyết**; Detailed Design chốt **ai sở hữu, ai gọi ai, contract nào đi qua boundary và file nào chứa trách nhiệm**. Không gộp hai phase. Không chạy full architectural workflow cho task Small.

## 5. Ranh giới bắt buộc

- Không sửa/push `main`, rewrite history, force-push hoặc tự merge.
- Tạo branch từ latest `main`. Docs-only có thể dùng `docs/<kebab-case-description>`; các loại branch khác phải có Issue ID theo CONTRIBUTING.
- Xin owner duyệt trước khi đổi gameplay, ownership/architecture, public contract, persisted data, network protocol, dependency hoặc scope đáng kể; tuân thủ Approval Matrix.
- Không thêm abstraction, interface, layer, framework hoặc cleanup nếu chưa có nhu cầu được chứng minh.
- Mỗi mutable fact có một authoritative owner. Projection/cache/snapshot không được trở thành nguồn sự thật thứ hai.
- Direct call cho request đến owner đã biết; event/signal để thông báo việc đã xảy ra. Không relay event nhiều tầng chỉ để routing request.
- Không đánh dấu **Verified** nếu thiếu acceptance evidence.

## 6. Execution loop và kiểm chứng

- Đọc AGENTS một lần; phân loại task; xác minh baseline/branch/PR; sau đó dùng bảng điều hướng để lấy context tối thiểu.
- Normal: ghi outcome, scope/non-goals, acceptance và test plan ngắn; preview flow trước khi đổi behavior.
- Architectural: hoàn tất Analysis → Detailed Design → Owner Approval trước Implementation.
- Khi nhiều nguồn độc lập cần đọc, truy vấn song song; ưu tiên file/đoạn cụ thể. Không đọc lại hoặc tải archive hàng loạt.
- Gom thay đổi cùng mục tiêu thành một PR có thể review độc lập; không chia nhỏ commit chỉ theo file.
- Dùng `python tools/run_tests.py <mode>` theo boundary: `quick` cho docs/validator, `logic` cho logic/scene/lifecycle cục bộ, `network` cho network/session/reconnect/replication, `full` cho thay đổi rộng hoặc không phân loại được. Với thay đổi hỗn hợp, lấy tier cao nhất. CI selector là nguồn chọn tier cho PR; không tự hạ tier.
- Nếu local toolchain không có, ghi local checks là Blocked/Not run và dùng CI làm evidence; không tuyên bố test chưa chạy thành đã chạy.
- Sau push, kiểm tra CI trên đúng head SHA mới nhất. Khi fail, đọc log và xác định nguyên nhân; chỉ rerun job khi có bằng chứng lỗi hạ tầng/tạm thời.
- Không chạy lại tier cao hơn nếu không có thay đổi/rủi ro mới chứng minh cần thiết. Không bỏ acceptance test bắt buộc để tiết kiệm thời gian.

## Verification và handoff

Chọn test theo boundary; exact commands ở VALIDATION/GODOT-TESTING. Ghi commit, command, môi trường và kết quả trung thực; bàn giao thay đổi, acceptance còn thiếu, rủi ro và bước tiếp theo.
