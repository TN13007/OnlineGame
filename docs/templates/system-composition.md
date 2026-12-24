# System Composition Template — <feature / workflow>

Dùng khi từ hai subsystem trở lên phối hợp để tạo một hành vi, cùng tác động lên state/tài nguyên, hoặc có thứ tự/xung đột cần quyết định.

Không thay thế [System Template](system-design.md), [System Lifecycle](../SYSTEM-LIFECYCLE.md), hay các quy tắc authority/network. Đây là bản thiết kế các **đường nối giữa hệ thống**.

## 1. Composition goal

- **Outcome:** hành vi quan sát được khi các hệ thống phối hợp.
- **Coordinator / composition root:** nơi wiring và điều phối.
- **Shared resource/state:** tài nguyên hoặc kết quả chỉ được có một writer.
- **Non-goals:**

## 2. Participants

| System | Trách nhiệm trong flow | State sở hữu | Public methods/events được dùng |
|---|---|---|---|
| | | | |

Không liệt kê class chỉ vì chúng cùng nằm trong scene; chỉ liệt kê participant có trao đổi dữ liệu hoặc ảnh hưởng thứ tự.

## 3. Connections

Ghi chính xác caller gọi gì, thay vì chỉ ghi “A phụ thuộc B”.

| From | To.method(input) | Kết quả / event | Khi nào gọi |
|---|---|---|---|
| | | | |

Chọn hình thức theo nhu cầu:

| Nhu cầu | Method contract mẫu |
|---|---|
| Gửi lệnh và cần biết chấp nhận/thất bại ngay | Caller gọi `target.TryX(command) -> Result` |
| Báo việc đã xảy ra, không yêu cầu consumer ra quyết định ngược | Publisher có `event Action<XEvent> XOccurred`; consumer xử lý bằng `OnXOccurred(XEvent)`; owner subscribe/unsubscribe |
| Đọc state do owner khác quản lý | Owner expose `GetSnapshot() -> XSnapshot` hoặc property chỉ đọc |
| Chuyển kết quả sang engine/transport/view | Port/adapter expose method theo tác vụ, ví dụ `Apply(result)` |

Không thêm EventBus, Service Locator hoặc dependency manifest runtime nếu chưa có vấn đề thực tế mà wiring tường minh không giải quyết được.

## 4. Execution order

Chỉ ghi thứ tự nếu thứ tự ảnh hưởng kết quả.

| Order | Caller | Call / operation | State owner cập nhật | Output dùng tiếp |
|---:|---|---|---|---|
| 1 | | | | |
| 2 | | | | |

Với simulation:
- Ai gọi coordinator mỗi tick?
- Tick nào chạy trước/sau physics?
- Mỗi subsystem có tự chạy loop riêng không?
- Có đảm bảo một writer cuối cùng cho shared resource không?

## 5. Conflict policy

Bắt buộc điền nếu các subsystem có thể đưa ra yêu cầu không tương thích.

| Conflict | Policy / winner | State bị ngắt giữ lại gì? | Ai resolve? |
|---|---|---|---|
| | | | |

Ghi rõ:
- Xung đột được giải quyết bằng priority, coexistence, composition hay rejection?
- Priority áp dụng cho cùng một kênh hay toàn bộ hành vi?
- Hệ thống bị từ chối/ngắt có nhận kết quả không?
- Cleanup của nó chỉ thu hồi state/resource do chính nó sở hữu.
- Nó không được tự ghi đè shared output hoặc dọn state của hệ thống thắng.

## 6. Lifecycle and failure propagation

- Khi participant dừng/reset, coordinator gọi ai?
- Event đến muộn hoặc lặp có bị bỏ qua không?
- Participant thất bại thì flow abort, retry hay tiếp tục?
- Ai unsubscribe và release dependency?
- Dùng lifecycle matrix trong [system-lifecycle.md](../SYSTEM-LIFECYCLE.md); không chép lại toàn bộ quy tắc ở đây.

## 7. Worked example — Player motion effects

Ví dụ contract, không bắt buộc tạo từng class riêng:

| Participant | Method contract gợi ý | Ý nghĩa |
|---|---|---|
| Dash | `TryStart(DashCommand) -> Result`, `Advance(delta) -> DashContribution`, `Interrupt(reason)` | Chủ sở hữu state/cooldown/hướng Dash; không ghi Player velocity |
| Stun | `Apply(StunCommand) -> Result`, `Advance(delta)`, `BlocksControl` | Khóa input/action; không tự dừng knockback |
| Knockback | `Apply(KnockbackCommand) -> Result`, `Advance(delta) -> MotionContribution` | Chủ sở hữu impulse/decay; không tự gọi motor |
| Coordinator | `Handle(command)`, `Tick(delta, normalIntent) -> MotionResult` | Gọi effects theo thứ tự, thu thập contribution và yêu cầu resolver |
| Resolver | `Resolve(snapshot) -> MotionResult` | Áp dụng conflict policy; không sở hữu timer/tween/physics body |
| Motor adapter | `Apply(MotionResult)` | Writer duy nhất lên CharacterBody2D trong tick |

Ví dụ policy:
- Knockback thay thế Dash contribution; Dash chuyển Interrupted và chỉ xóa state của Dash.
- Stun khóa normal input nhưng có thể đồng tồn tại với Knockback.
- Resolver tạo một MotionResult; motor áp dụng đúng một lần.
- Dash presentation dừng trail/animation của Dash; không được gọi motor Stop hoặc xóa VFX của Knockback.

Chỉ tách riêng effect thành class/component khi nó có state, rule, lifetime hoặc test boundary riêng. Không tạo một base Effect chỉ vì mọi effect đều có duration.

## 8. Verification

| Scenario | Expected result |
|---|---|
| Mỗi participant chạy riêng | Contract và state owner đúng |
| Hai participant cùng hoạt động | Policy xác định, không phụ thuộc callback order |
| Conflict đến đúng thời điểm hết hạn | Tie-break rõ ràng, deterministic |
| Effect bị reject/interrupted | Chỉ state/resource của nó được cleanup |
| Duplicate/late event | Không kích hoạt hoặc cleanup nhầm activation mới |
| Coordinator reset/exit | Các participant và subscription được dừng đúng owner |
| Integration | Shared resource chỉ được apply bởi writer đã chỉ định |
