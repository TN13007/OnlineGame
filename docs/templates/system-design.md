# System Design Template — <system>

Dùng khi tạo hoặc thay đổi một subsystem có state, workflow hoặc boundary riêng. Đây là mẫu thiết kế; không phải interface/base class bắt buộc.

## 1. Responsibility

- **Purpose:** hệ thống làm một việc gì?
- **Role:** Domain / Runtime / Inbound Adapter / Outbound Adapter / Resource Owner / Presentation / Composition.
- **State owned:** state hệ thống này là writer.
- **Dependencies:** hệ thống/dữ liệu chỉ được mượn hoặc gọi.
- **Entry point:** caller bắt đầu use case bằng method nào?

## 2. Public contract

Chỉ ghi member mà caller bên ngoài thực sự cần.

| Member | Caller | Input | Output / event | State changed |
|---|---|---|---|---|
| | | | | |

### Method shapes by role

| Role | Method thường dùng | Chỉ thêm khi |
|---|---|---|
| **Domain / Rule** | `TryX(command) -> Result`; read-only property hoặc `GetSnapshot()` | Có state transition hoặc consumer cần đọc state |
| **Application / Runtime** | `Handle(command) -> Result`; `Tick(delta)`; optional `GetSnapshot()` / `event Action<XEvent> XOccurred` | Có workflow/thời gian cần điều phối; chỉ thêm snapshot/event khi consumer cần; chỉ định một Tick caller |
| **Inbound Adapter** | `OnInput...`, RPC handler, physics callback | Nhận dữ liệu từ boundary; validate/normalize rồi chuyển command |
| **Outbound Adapter** | `Apply(result)`, `Publish(snapshot)` | Chiếu kết quả sang engine/network/transport |
| **Presentation** | `Present(snapshot)`, `PlayEffect()`, `StopEffect()` | Có output hình/âm thanh/UI; chỉ dọn hiệu ứng do nó sở hữu |
| **Resource Owner** | `Initialize()`, `Start()`, `Stop()` | Thật sự sở hữu resource có lifecycle |
| **Composition Root** | Constructor/wiring, engine lifecycle callback | Tạo dependency và nối contract; không chứa gameplay rule |
| **Configuration** | Data, không cần runtime method | Chỉ chứa giá trị đã validate |

Không mặc định thêm `Tick`, `Reset`, `Initialize`, `Stop`, event hoặc snapshot. Mỗi method phải có caller và trách nhiệm cụ thể. Không tách `CanX()` và `DoX()` nếu state có thể đổi giữa hai lần gọi; ưu tiên một `TryX()` trả Result.

## 3. Execution

- **Order:** bước nào phải chạy trước?
- **Time owner:** ai cấp delta/clock và gọi Tick?
- **Result path:** kết quả trả trực tiếp hay phát event?
- **Reject/late input:** caller nhận kết quả gì? State có được giữ nguyên không?
- **Reset boundary:** sự kiện nào reset state?

## 4. Relevant verification

Liệt kê test cho contract của chính hệ thống này: transition hợp lệ/từ chối, boundary, duplicate/late input, hoặc adapter/lifecycle nếu có. Dùng [Godot Testing](../GODOT-TESTING.md) khi cần chọn cách kiểm thử engine hoặc multiplayer.

Nếu hệ thống sở hữu resource/callback có lifecycle riêng, dùng [System Lifecycle Template](system-lifecycle.md). Không chép lại quy tắc lifecycle/network ở đây.
