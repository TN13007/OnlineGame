# System Composition Template — <feature / workflow>

Dùng khi từ hai hệ thống trở lên trao đổi command/event/snapshot, chia sẻ một resource, cần thứ tự chạy hoặc có thể xung đột.

## 1. Outcome and coordinator

- **Outcome:** gameplay/flow quan sát được.
- **Coordinator:** nơi gọi các public contract theo thứ tự.
- **Shared output/resource:** state hoặc resource có một writer cuối cùng.

## 2. Participants

Chỉ liệt kê hệ thống thực sự trao đổi dữ liệu hoặc ảnh hưởng thứ tự.

| System | Vai trò trong flow | State owned | Public contract được dùng |
|---|---|---|---|
| | | | |

## 3. Connections

Ghi chính xác method và payload, không chỉ ghi “A phụ thuộc B”.

| From | To.method(input) / handler(event) | Result / event | When |
|---|---|---|---|
| | | | |

Chọn cách nối:
- Command cần phản hồi ngay: direct call → typed Result.
- Notification về việc đã xảy ra: typed event → handler; ghi rõ ai subscribe/unsubscribe.
- Query: read-only property hoặc `GetSnapshot() -> Snapshot`.
- Tác động engine/network/view: output port hoặc adapter method.

## 4. Execution and conflict

Chỉ điền nếu thứ tự hoặc xung đột ảnh hưởng kết quả.

| Order | Caller | Operation | State owner / output |
|---:|---|---|---|
| | | | |

| Conflict | Policy (coexist / priority / compose / reject) | Resolve by | Interrupted system cleanup |
|---|---|---|---|
| | | | |

Nêu tie-break khi hai event đến cùng tick/deadline. Không để callback order quyết định gameplay. Hệ thống bị ngắt chỉ thu hồi state/resource của chính nó; không được ghi đè shared output hoặc dọn dữ liệu của hệ thống thắng.

## 5. Failure and verification

- Participant lỗi thì flow abort, retry, reject hay tiếp tục?
- Duplicate/late event ảnh hưởng participant nào?
- Test integration nào chứng minh đúng connection, ordering và conflict policy?

Nếu composition có timer/node/subscription hoặc lifetime phụ thuộc nhau, dùng [System Lifecycle Template](system-lifecycle.md) và [System Lifecycle rules](../SYSTEM-LIFECYCLE.md). Không lặp lại quy định authority/network; chỉ link phần áp dụng.
