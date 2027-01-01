# AGENTS.md

Đây là entry point AI duy nhất của repo. Đọc file này đúng một lần đầu task; sau đó điều hướng đến đúng source và tài liệu theo hướng dẫn bên dưới.

## Nguồn sự thật và quyền quyết định

- Chủ repo quyết định gameplay, kiến trúc, acceptance và merge. AI chỉ triển khai scope đã được duyệt.
- Code, scene và resource trên `main` là implementation tích hợp. Issue mô tả yêu cầu; PR/branch chưa merge là đề xuất; Vision là ý định sản phẩm.
- Khi docs lệch code, xác minh source/scene/test liên quan. Không tự sửa ADR hoặc suy diễn quyết định chưa được owner xác nhận.
- Test/log chỉ chứng minh đúng kịch bản đã chạy. CI xanh không thay manual playtest.
- Không tuyên bố đã đọc, sửa, chạy hoặc xác minh thứ không có bằng chứng.

## Task level

| Mức | Ví dụ | Quy trình đọc |
|---|---|---|
| **Small** | Typo, link, một đoạn docs, sửa cục bộ hiển nhiên | Chỉ đọc file đích và validator liên quan. |
| **Normal** | Bug/feature có scope rõ trong boundary hiện hữu | Đọc Issue/PR, tìm source/test bị ảnh hưởng trước. Chỉ mở domain doc nếu cần xác nhận contract, ownership, invariant hoặc lifecycle mà source chưa làm rõ. |
| **Architectural** | Đổi ownership/lifecycle, API, persisted data, network protocol, dependency, scene contract hoặc quyết định khó đảo ngược | Chạy Analysis (§4) và Detailed Design (§5) trong WORKFLOW; đọc đúng các mục liên quan của SYSTEM-LIFECYCLE, ADR và domain docs; nghiên cứu/so sánh phương án, rủi ro, validation; xin owner duyệt trước khi implement. |

## Luồng đọc

1. Phân loại task, xác định subsystem và tìm code bị ảnh hưởng trước (tìm class/method trong `scripts/`, scene/resource liên quan và `tests/`).
2. Mở **một** tài liệu domain theo bảng dưới khi cần hiểu ownership, invariant, lifecycle hoặc contract; tìm heading trước rồi chỉ đọc mục liên quan.
3. Chỉ đọc thêm tài liệu khi task thực sự vượt sang boundary khác; nêu rõ dependency/câu hỏi cần xác minh.
4. Không đọc mặc định: `docs/history/`, `SESSION-LOG`, `PROJECT-STATUS`, `FEATURE-CATALOG`, `PROJECT-VISION`.
5. Dừng khi đã có đủ evidence cho scope và acceptance. Không tải lại file chưa thay đổi hoặc đã có đầy đủ trong context.

| Task chạm tới | Source cần tìm trước | Domain doc chính |
|---|---|---|
| Character, máu, di chuyển, Player control | `scripts/character/`, `scripts/player/` | [CHARACTER](docs/CHARACTER-ARCHITECTURE.md) |
| Inventory, slot, stack, chọn item | `scripts/character/CharacterInventory.cs` | [INVENTORY](docs/INVENTORY-ARCHITECTURE.md) |
| Item, súng, dao và item runtime | `scripts/items/`, `scripts/combat/` | [ITEM](docs/ITEM-ARCHITECTURE.md) |
| Match, Round, điểm, economy | `scripts/match/`, `scripts/round/` | [MATCH](docs/MATCH-ARCHITECTURE.md) |
| Room, lobby, reconnect | `scripts/lobby/` | [ROOM](docs/ROOM-ARCHITECTURE.md) |
| Bomb và mode objective | `scripts/modes/` | [MODE](docs/MODE-ARCHITECTURE.md) |
| RPC, authority, replication | `scripts/network/`, `*Network.cs` | [NETWORK](docs/NETWORK-ARCHITECTURE.md) |
| Vision, FOV, visibility production | `scripts/vision/` | [ARCHITECTURE-MAP – Vision and visibility](docs/ARCHITECTURE-MAP.md#vision-and-visibility); lifecycle chi tiết: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md) |
| Vision standalone prototype | `scripts/vision/`, `scenes/tests/` | [VISION-PROTOTYPE](docs/VISION-PROTOTYPE.md) |

### Chỉ mở thêm khi cần

- C# naming, class responsibility, encapsulation, folder/scene convention: [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md).
- Analysis, Detailed Design, approval và workflow: [WORKFLOW](docs/WORKFLOW.md); branch/commit/PR: [CONTRIBUTING](CONTRIBUTING.md).
- Ownership, startup/shutdown, reset, disconnect, reconnect, late callback: [SYSTEM-LIFECYCLE](docs/SYSTEM-LIFECYCLE.md), chỉ mục liên quan.
- Điều phối tổng thể hoặc dependency xuyên subsystem: [ARCHITECTURE-MAP](docs/ARCHITECTURE-MAP.md), [DEPENDENCY-MATRIX](docs/DEPENDENCY-MATRIX.md).
- Contract Player/Character đang đề xuất: [PLAYER-CHARACTER-FLOW-CONTRACTS](docs/PLAYER-CHARACTER-FLOW-CONTRACTS.md). Đây là proposal; đối chiếu source để biết implementation hiện tại.
- Test strategy/manual playtest: [GODOT-TESTING](docs/GODOT-TESTING.md); command/validator: [VALIDATION](docs/VALIDATION.md); evidence/Ready/Done: [QUALITY-GATES](docs/QUALITY-GATES.md).
- Audit/refactor prioritization: [ARCHITECTURE-AUDIT-MATRIX](docs/ARCHITECTURE-AUDIT-MATRIX.md), [SUBSYSTEM-ARCHITECTURE-REVIEW](docs/SUBSYSTEM-ARCHITECTURE-REVIEW.md). Đây là review baseline, không tự động là target architecture.
- Product intent/feature state/backlog: [PROJECT-VISION](docs/PROJECT-VISION.md), [FEATURE-CATALOG](docs/FEATURE-CATALOG.md), [PROJECT-MANAGEMENT](docs/PROJECT-MANAGEMENT.md); chỉ mở đúng nguồn cần thiết.
- Brief/template: [PRODUCT-BRIEF-TEMPLATE](docs/PRODUCT-BRIEF-TEMPLATE.md), [IMPLEMENTATION-BRIEF-TEMPLATE](docs/IMPLEMENTATION-BRIEF-TEMPLATE.md). Dùng đúng template theo loại task.
- Map authoring: [MAP-AUTHORING](docs/MAP-AUTHORING.md); asset/license: [ASSET-PIPELINE](docs/ASSET-PIPELINE.md); release/export: [RELEASE](docs/RELEASE.md); balance: [BALANCE-SIMULATION](docs/BALANCE-SIMULATION.md).
- ADR: [Decision Records](docs/decisions/README.md) và ADR cụ thể liên quan; không đọc mọi ADR mặc định.
- Finding/handoff: [SESSION-LOG](docs/SESSION-LOG.md); archive chỉ tra theo Issue, subsystem, lỗi hoặc commit cụ thể.
- `docs/ai/` là workflow kit tham khảo chung, không phải entry point hay nguồn canonical thứ hai. Chỉ mở khi cần chủ đề dùng chung chưa được tài liệu OnlineGame quy định.

## Điều hướng theo phase

| Phase | Mục tiêu | Nguồn/đầu ra |
|---|---|---|
| **Context Check** | Hiểu yêu cầu, scope, baseline, Issue/PR và source liên quan | AGENTS + yêu cầu/Issue/PR + source/test cần thiết. |
| **System & Architecture Analysis** | Hiểu vấn đề, nghiên cứu, so sánh hướng giải quyết và rủi ro | [WORKFLOW §4](docs/WORKFLOW.md#4-system-architecture-analysis). Architectural chạy đầy đủ; Normal chỉ áp dụng lens liên quan. Chốt vấn đề/evidence/phương án, chưa thiết kế từng class. |
| **Detailed Design** | Chốt class responsibility, state owner, contract, dependency, flow, lifecycle, file placement | [WORKFLOW §5](docs/WORKFLOW.md#5-detailed-design-and-class-boundaries) và [GODOT-DEVELOPMENT](docs/GODOT-DEVELOPMENT.md). Architectural phải có class map; Normal áp dụng phần liên quan khi đổi boundary. |
| **Owner Approval** | Duyệt thay đổi cần quyền quyết định của owner | [WORKFLOW §6](docs/WORKFLOW.md#6-approval-matrix). |
| **Implementation** | Code đúng scope và thiết kế đã duyệt | [WORKFLOW §7](docs/WORKFLOW.md#7-branch-and-implementation), [CONTRIBUTING](CONTRIBUTING.md). |
| **Verification** | Kiểm chứng acceptance và boundary bị ảnh hưởng | [WORKFLOW §8](docs/WORKFLOW.md#8-verification), GODOT-TESTING, VALIDATION. |
| **Handoff / PR** | Ghi thay đổi, evidence, giới hạn và việc còn lại | [WORKFLOW §9](docs/WORKFLOW.md#9-reflection-handoff-and-pr). Cập nhật status/log chỉ khi trạng thái hoặc finding thực sự thay đổi. |

Analysis chọn **hướng giải quyết**; Detailed Design chốt **ai sở hữu dữ liệu, ai gọi ai, contract nào đi qua boundary và file nào chứa trách nhiệm**. Không gộp hai phase hoặc chạy full architectural workflow cho Small task.

## Ranh giới bắt buộc

- Xác minh branch, worktree, remote và latest `main`; không ghi đè work chưa xác nhận.
- Không sửa/push `main`, rewrite history, force-push hoặc tự merge.
- Tạo branch từ latest `main`. Docs-only có thể dùng `docs/<kebab-case-description>`; các branch khác phải có Issue ID theo CONTRIBUTING.
- Xin owner duyệt trước khi đổi gameplay, ownership/architecture, public contract, persisted data, network protocol, dependency hoặc scope đáng kể.
- Không thêm abstraction/framework, interface, layer hoặc cleanup nếu chưa có nhu cầu được chứng minh.
- Mỗi mutable fact có một authoritative owner. Projection/cache/snapshot không phải nguồn sự thật thứ hai.
- Direct call cho request đến owner đã biết; event/signal để thông báo việc đã xảy ra. Không relay event nhiều tầng chỉ để routing request.
- Không đánh dấu **Verified** nếu thiếu acceptance evidence.

## STOP triggers và xử lý

Các điều kiện STOP dưới đây áp dụng theo phạm vi và mức độ rủi ro của task. Không yêu cầu mọi task phải có đầy đủ mọi artifact thiết kế.

### Phạm vi áp dụng

- **Small:** chỉ yêu cầu thông tin cần để xác định thay đổi cục bộ và cách validate file đích. Không yêu cầu Ownership, Invariant, Detailed Design hoặc AC riêng nếu chúng không liên quan.
- **Normal:** yêu cầu đủ thông tin cho behavior, owner, contract, invariant và acceptance bị ảnh hưởng. Chỉ yêu cầu phần thiết kế liên quan đến boundary đang thay đổi.
- **Architectural:** phải hoàn tất Analysis, Detailed Design và các quyết định cần Owner Approval theo WORKFLOW trước khi implementation.

### Bắt buộc STOP khi

1. **Thiếu thông tin thiết kế bắt buộc.** Sau khi kiểm tra Issue, source, scene/resource, test và tài liệu liên quan, AI vẫn không xác định được thông tin cần thiết để thực hiện đúng scope — ví dụ authoritative owner, contract hiện hành, behavior cần giữ hoặc quyết định mà Approval Matrix giao cho owner. Không coi một block không liên quan là thông tin bắt buộc.
2. **Không xác định được cách verification phù hợp.** Một invariant hoặc acceptance criterion bị ảnh hưởng không có phương pháp kiểm chứng có thể nêu rõ. Phương pháp hợp lệ có thể là unit, integration, contract, end-to-end, manual playtest, benchmark hoặc fault-injection scenario tùy loại yêu cầu. Không bắt buộc mọi yêu cầu phải có automated test. Nếu phương pháp đã xác định nhưng chưa chạy, ghi Not run/Blocked; không coi đó là lý do phải dừng thiết kế.
3. **Mâu thuẫn với quyết định đã được chấp nhận.** Yêu cầu hoặc thiết kế đề xuất mâu thuẫn với ADR có trạng thái accepted hoặc quyết định thiết kế đã được owner duyệt trước đó. AI phải nêu quyết định và evidence liên quan; không tự chọn quyết định nào bị thay thế. Mâu thuẫn giữa tài liệu và implementation phải được điều tra theo quy tắc nguồn sự thật, không tự động kết luận ADR đã bị thay thế.
4. **Chạm protected path/boundary hoặc thay đổi cần approval.** Task yêu cầu sửa path đã được owner chỉ định rõ là protected, hoặc thực hiện loại thay đổi cần Owner Approval theo WORKFLOW §6, nhưng chưa có approval tương ứng. Không tự suy ra Main.cs hay file nào khác là protected nếu chưa có chỉ định rõ. Việc liệt kê file trong PR không thay thế approval.
5. **Vượt scope đã duyệt.** Để hoàn thành task, AI cần thêm behavior, thay đổi owner, dependency, public contract, persisted data, network behavior hoặc sửa file ngoài scope đã duyệt. Không tự đưa phần phát sinh vào implementation hiện tại.

### Hành động khi STOP

- Dừng phần implementation phụ thuộc vào thông tin hoặc quyết định đang thiếu. Không tiếp tục bằng cách tự chọn một phương án.
- Nêu trigger số mấy, evidence cụ thể (file, symbol, Issue/PR, ADR hoặc test), tác động nếu tiếp tục và chính xác quyết định/thông tin còn thiếu.
- Đề xuất tối đa các hướng giải quyết thực sự khả thi khi điều đó giúp owner quyết định; không trình bày giả định như quyết định đã được chấp nhận.
- Chỉ tiếp tục phần công việc độc lập nếu phần đó không phụ thuộc vào vấn đề đang STOP và vẫn nằm trong scope đã duyệt.
- Không hỏi lại thông tin đã có thể xác minh từ repository hoặc conversation hiện tại.

### Giới hạn của assumptions

AI chỉ được dùng assumption cho chi tiết kỹ thuật triển khai có rủi ro thấp và không làm thay đổi behavior đã duyệt, ownership, invariant, dependency direction, public contract, persisted data, network behavior hoặc scope. Phải liệt kê assumption trong PR và nêu lý do cần assumption đó.

Nếu một assumption có thể làm thay đổi bất kỳ mục nào ở trên, đó là owner decision, không phải implementation assumption: STOP và xin duyệt trước khi triển khai. Không dùng mục Assumptions trong PR để hợp thức hóa quyết định sau khi đã code.

## Execution loop và kiểm chứng

- Đọc AGENTS một lần; phân loại task; xác minh baseline/branch/PR; tìm source/test trước rồi mới mở tài liệu cần thiết.
- Normal: ghi outcome, scope/non-goals, acceptance và test plan ngắn; preview flow trước khi đổi behavior.
- Architectural: hoàn tất Analysis → Detailed Design → Owner Approval trước Implementation.
- Khi nhiều nguồn độc lập cần đọc, truy vấn song song; ưu tiên symbol/heading cụ thể. Không đọc archive hàng loạt.
- Gom thay đổi cùng mục tiêu thành một PR có thể review độc lập. Không commit riêng từng file chỉ để chia nhỏ cùng một mục tiêu.
- Dùng `python tools/run_tests.py <mode>` theo boundary: `quick` cho docs/validator, `logic` cho logic/scene/lifecycle cục bộ, `network` cho network/session/reconnect/replication, `full` cho thay đổi rộng hoặc không phân loại được. Với thay đổi hỗn hợp, lấy tier cao nhất. CI selector là nguồn chọn tier cho PR; không tự hạ tier.
- Nếu local toolchain không có, ghi local checks là Blocked/Not run và dùng CI làm evidence; không tuyên bố test chưa chạy thành đã chạy.
- Sau push, kiểm tra CI trên đúng head SHA mới nhất. Khi fail, đọc log và xác định nguyên nhân; chỉ rerun khi có bằng chứng lỗi hạ tầng/tạm thời.
- Không chạy tier cao hơn nếu không có thay đổi/rủi ro mới chứng minh cần thiết. Không bỏ acceptance test bắt buộc để tiết kiệm thời gian.

## Verification và handoff

Chọn test theo boundary; exact commands ở VALIDATION/GODOT-TESTING. Ghi commit, command, môi trường và kết quả trung thực; bàn giao thay đổi, acceptance còn thiếu, rủi ro và bước tiếp theo.
