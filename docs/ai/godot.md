# Godot C# — quy tắc phát triển

## Naming
| Thành phần | Quy tắc |
|---|---|
| Class, struct, enum, method, property, event | PascalCase |
| Interface | I + PascalCase |
| Private field | _camelCase |
| Local, parameter | camelCase |
| File C#, Node | PascalCase |
| Thư mục, scene, resource, input action, content ID | snake_case |
| JSON property | camelCase |
| Enum-like serialized value | Theo quy ước repo; mặc định PascalCase |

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
- Dependency truyền rõ qua constructor/khởi tạo hoặc exported reference phù hợp.
- Tránh hard-code resource path và node path sâu khi có cách tham chiếu ổn định hơn.
- Main/root scene nên giữ vai trò composition và input routing, không trở thành nơi chứa toàn bộ gameplay.
- Shared Resource mô tả dữ liệu loại; node instance giữ trạng thái riêng. Không lưu mutable state của từng instance vào Resource dùng chung.
- Prototype trước, extract sau: có thể thử nhanh hành vi trong script hiện có; chỉ tách khi hành vi được chấp nhận hoặc độ phức tạp thực tế yêu cầu.

## Scene, resource và signal
- Không tạo child scene hoặc kế thừa scene chỉ để chia vài node; dùng khi có component/layout thực sự dùng chung.
- Signal phải có vòng đời subscribe/unsubscribe rõ. Không dùng signal như global event bus.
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

## Trước khi sửa
Theo dõi luồng: input → owner/controller → state → world/UI/audio feedback. Xác định ai sở hữu state và ai có quyền thay đổi nó. Kiểm tra các caller và feature liên quan trước khi đổi method hoặc signal.
