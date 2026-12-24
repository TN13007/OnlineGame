# System Template — <system name>

Dùng cho subsystem có state, workflow hoặc boundary riêng. Chỉ điền mục áp dụng; không tạo class/hook chỉ để khớp mẫu.

Quy tắc nền đã có nguồn riêng: [Architecture Map](../ARCHITECTURE-MAP.md), [System Lifecycle](../SYSTEM-LIFECYCLE.md), [Networking](../NETWORKING.md), [Godot Development](../GODOT-DEVELOPMENT.md).

## 1. Identity

- **Purpose:** một trách nhiệm duy nhất.
- **Role:** Domain / Runtime / Inbound Adapter / Outbound Adapter / Resource Owner / Presentation / Composition.
- **State owned:** state mà hệ thống này là writer.
- **Dependencies borrowed:** state/service chỉ được đọc hoặc gọi.
- **Authority / lifetime:** ai được phép chạy và state sống đến đâu.
- **Non-goals:**

## 2. Public contract

Liệt kê method/event/snapshot thực sự được caller khác sử dụng. Không liệt kê private helper.

| Member | Caller | Input | Output / event | State thay đổi |
|---|---|---|---|---|
| | | | | |

## 3. Chọn method theo vai trò

Đây là hình dạng thường gặp, không phải interface bắt buộc:

| Role | Method thường cần | Chỉ thêm khi |
|---|---|---|
| **Domain / Rule** | `TryApply(Command) -> Result` hoặc method theo nghiệp vụ như `ApplyDamage(amount) -> DamageResult` | Cần đọc xuyên boundary: expose property/snapshot chỉ đọc. Không tách `CanX()` và `DoX()` nếu kiểm tra rồi thực hiện có thể bị lệch state. |
| **Application / Runtime** | `Handle(Command) -> Result`; `Tick(deltaSeconds)`; `event Action<SomethingHappenedEvent> SomethingHappened` | Có workflow/thời gian cần điều phối; chỉ thêm event khi consumer cần nhận thông báo. Chỉ một owner được gọi Tick và thứ tự phải rõ. |
| **Inbound Adapter** | Method callback của boundary, ví dụ `OnInput...`, RPC handler, `OnBodyEntered(...)` | Khi phải nhận input/RPC/physics callback. Validate boundary, chuẩn hóa rồi gọi owner; không tự quyết định domain outcome. |
| **Outbound Adapter / Port** | Method theo tác vụ, ví dụ `Apply(snapshot)`, `Move(result)`, `Publish(snapshot)` | Khi cần chiếu kết quả sang Godot, physics, replication hoặc transport. |
| **Presentation** | `Present(snapshot)`; `PlayEffect(...)` / `StopEffect(...)` | Có output hình/âm thanh/UI hoặc hiệu ứng tạm. Chỉ sở hữu tài nguyên trình diễn của mình. |
| **Resource Owner** | `Initialize(...)`, `Start()`, `Stop()` hoặc cleanup tương đương | Thực sự tạo/đăng ký timer, node, subscription, task, peer hoặc registry. Stop/cleanup phải an toàn khi gọi lặp nếu lifecycle có thể gọi lặp. |
| **Composition Root** | Constructor/wiring, `_Ready()`, `_ExitTree()` khi dùng Godot lifecycle | Chỉ tạo dependency và nối contract; không chứa gameplay rule. |
| **Configuration** | Không cần runtime method; expose dữ liệu đã validate | Khi có authored/validated values dùng chung. |

Không mặc định mọi hệ thống phải có `Initialize`, `Tick`, `Reset`, `Stop` hoặc event. Mỗi method phải có caller, mục đích và boundary rõ ràng.

## 4. Execution contract

- **Entry point:** ai gọi method nào để bắt đầu use case?
- **Order:** các bước nào phải theo thứ tự?
- **Result:** caller nhận kết quả đồng bộ hay một event/snapshot sau đó?
- **Rejection:** lỗi nào trả về Result, lỗi nào được log/propagate?
- **Time:** ai sở hữu clock/delta và ai gọi Tick?
- **Reset:** sự kiện nào reset state? Reset khác Dispose ở điểm nào?

## 5. Lifecycle / failure

Chỉ ghi khác biệt riêng của hệ thống; phần lifecycle chung dùng [system-lifecycle.md](system-lifecycle.md).

- Dependencies valid từ lúc nào?
- Late/duplicate command hoặc callback được xử lý thế nào?
- Partial initialization rollback ra sao?
- Callback/subscription/timer nào cần ngắt?
- Cleanup do owner nào thực hiện?

## 6. Verification

| Test | Điều cần chứng minh |
|---|---|
| Rule / state transition | Valid, rejected, duplicate, boundary; reject không mutate |
| Runtime | Ordering, time boundary, repeated/late command |
| Adapter | Input normalization và boundary validation |
| Lifecycle | Partial failure, repeated cleanup, không còn callback/resource mồ côi |
| Integration | Hợp đồng với dependency thật |

Chỉ liệt kê loại test có áp dụng; ghi rõ test/manual nào chưa chạy.
