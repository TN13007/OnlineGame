# Godot C# — chuẩn dùng chung

> Đây là nguyên tắc nền. Với OnlineGame, `docs/GODOT-DEVELOPMENT.md` là nguồn canonical cho version, naming, project layout, C# style, ownership, scene/resource và workflow Godot. Không để hai file định nghĩa hai chuẩn khác nhau.

## Naming
| Thành phần | Quy tắc mặc định |
|---|---|
| Class, struct, enum, method, property, event | PascalCase |
| Interface | I + PascalCase |
| Private field | _camelCase |
| Local, parameter | camelCase |
| File C#, Node | Theo convention của repo |
| Thư mục, scene, resource, input action | Theo convention của repo |
| JSON property | camelCase |

ID ổn định phải tách khỏi tên hiển thị. Không đổi ID đã lưu hoặc được tham chiếu nếu chưa có kế hoạch migration và duyệt.

## C# style
- Tuân theo phiên bản .NET/Godot và style hiện có của repo.
- Access modifier rõ ràng; ưu tiên property thay public mutable field khi phù hợp.
- Dùng `var` khi kiểu đã rõ; nullable theo cấu hình repo.
- Không nuốt exception; chỉ bắt lỗi khi có cách xử lý hoặc bổ sung ngữ cảnh hữu ích.
- `async/await` chỉ dùng cho công việc thực sự bất đồng bộ.
- Giữ braces nhất quán; không đổi style toàn repo trong một feature.
- `.editorconfig`, analyzer và CI là nguồn enforce nếu đã cấu hình; tài liệu không tự chứng minh chúng đang chạy.

## Ownership và kiến trúc
- Scene sở hữu composition và node hierarchy; feature sở hữu gameplay rules.
- UI hiển thị state và chuyển ý định người chơi; không sở hữu luật gameplay.
- Dependency truyền rõ qua cơ chế phù hợp với repo; tránh tìm ngược owner qua node tree hoặc hard-code path sâu.
- Shared Resource mô tả dữ liệu loại; node instance giữ trạng thái riêng. Không lưu mutable state của từng instance vào Resource dùng chung.
- Chỉ tách component/layer khi có trách nhiệm và lợi ích thực tế; không thêm framework dự phòng.

## Scene, resource và signal
- Signal có vòng đời subscribe/unsubscribe rõ; không dùng signal như global event bus.
- Không thêm autoload nếu không thật sự cần trạng thái/dịch vụ toàn cục.
- Animation là trình diễn; gameplay state không phụ thuộc animation kết thúc trừ khi đó là hợp đồng gameplay có chủ đích.
- Không phụ thuộc thứ tự node trong scene nếu có thể dùng reference/ownership rõ ràng.

## File Godot
`.tscn`, `.tres`, `project.godot`, `.uid`, `.import` là dữ liệu có cấu trúc.
- Không xóa `.uid` hoặc `.import` như dọn rác.
- Khi rename/move resource, tìm và xác minh mọi reference.
- Chỉnh scene phức tạp bằng Godot editor khi phù hợp; sau chỉnh sửa thủ công phải chạy import và mở scene bị ảnh hưởng.
- Không commit `.godot/` hoặc cache tương tự.
- Không tự thay đổi phiên bản Godot/.NET, render mode, input contract hoặc cấu hình project diện rộng trong task feature.
