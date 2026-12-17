# Kiểm chứng — test, validation và CI

> Với OnlineGame, dùng `docs/VALIDATION.md` cho exact commands/CI, `docs/GODOT-TESTING.md` cho test selection và manual playtest, `docs/QUALITY-GATES.md` cho evidence và Ready/Done. File này chỉ cung cấp nguyên tắc chung.

## Chọn tầng theo rủi ro
| Tầng | Dùng để kiểm |
|---|---|
| Unit | Luật deterministic, tính toán, state transition |
| Integration | Scene, resource, signal và vòng đời kết hợp |
| Contract | Tương thích schema, save data, protocol hoặc resource |
| End-to-end | Hành trình người chơi qua nhiều hệ thống |
| Smoke | Khởi động entry point/main scene |
| Manual | Cảm giác, nhịp, readability, trải nghiệm thực tế |

Không feature nào cần đủ mọi tầng. Không tạo test chỉ để tăng số lượng.

## Hành trình cốt lõi
Mỗi game nên có automated test phù hợp cho hành trình cốt lõi khi công cụ và kiến trúc cho phép. Nếu chưa có:
- Ghi rõ đây là khoảng trống.
- Đề xuất test nhỏ nhất phù hợp.
- Không tự dựng framework lớn hoặc test brittle chỉ để đạt chỉ tiêu.

Test hành trình nên kiểm: vào cảnh → kích hoạt hành động chính → state thay đổi đúng → feedback/kết quả quan sát được. Mở rộng regression cho chỗ lỗi khó nhận ra nếu chỉ chơi lại thủ công hoặc có thể phá feature cũ.

## Unified validation
Ưu tiên một entry point dùng chung local và CI. Không duy trì hai bộ logic kiểm tra khác nhau.
Nhóm kiểm tra tùy repo: naming, JSON, InputMap, scene structure, Markdown links, C# formatting/analyzers, unit tests, Godot import, build, startup và smoke.
Không thêm validator cho quy tắc chưa ổn định hoặc không có cách kiểm chứng đáng tin.

## Trình tự verify
1. Kiểm tra diff và phạm vi.
2. Chạy test nhỏ nhất liên quan.
3. Chạy validator và test suite phù hợp.
4. Chạy build/import/smoke theo thay đổi và CI của repo.
5. Đọc log; sửa lỗi do thay đổi gây ra.
6. Chạy lại trên commit cuối cùng.
7. Xác nhận CI đúng head SHA của PR.

## Kết luận được phép
| Kết quả | Chỉ kết luận |
|---|---|
| Validator pass | Các quy tắc validator đã kiểm đều đạt |
| Build pass | Code compile |
| Import pass | Tài nguyên import được |
| Smoke pass | Entry point khởi động |
| Integration pass | Boundary đã kiểm đúng trong test |
| Manual pass | Hành vi cụ thể đã được người chơi xác nhận |

## Ghi bằng chứng
Ghi branch, commit SHA, phiên bản Godot/.NET, platform, lệnh/kịch bản, kết quả, log cần thiết và phần chưa kiểm.
Dùng trạng thái Passed / Failed / Blocked / Skipped / Not run. Không biến Skipped/Not run thành Passed.

## Theo mốc nếu dự án có mốc
- First playable: core loop chạy trọn, automated journey test phù hợp và chủ repo chơi thử.
- Vertical slice: trải nghiệm đại diện đủ liền mạch; kiểm tra regression và boundary quan trọng.
- Release candidate: không còn lỗi nghiêm trọng chưa xử lý; CI, export và chạy trên máy đích; license/attribution đã kiểm.
