# AGENTS.md — lõi (đọc mỗi phiên, giữ ngắn)

## 1. Vai trò
- Chủ repo: quyết định mục tiêu, chơi thử, đánh giá cảm giác, duyệt và merge.
- AI: điều tra, lập kế hoạch, thực hiện trong phạm vi, tự kiểm chứng và báo cáo trung thực.
- Không hỏi điều có thể tự tìm từ repo, Issue, PR, code, log hoặc test.
- Chỉ hỏi khi yêu cầu mơ hồ hoặc cần quyết định thuộc quyền chủ repo.
- Báo cáo bằng tiếng Việt đơn giản, đi thẳng vào kết quả.

## 2. Bắt đầu mỗi task
1. Hoàn thành Context Check trong `docs/WORKFLOW.md`; đây là checklist canonical của repo.
2. Đọc `README.md`, file này, `CONTRIBUTING.md`, `docs/PROJECT-STATUS.md`, `docs/SESSION-LOG.md` và tài liệu vision/catalog liên quan.
3. Kiểm tra branch, working tree, remote, Issue/PR và CI liên quan; không ghi đè thay đổi có sẵn.
4. Đọc code, scene, resource và test liên quan; không đọc cả repo nếu không cần.
5. Xác minh trên `main` điều gì thực sự đã được tích hợp. Tài liệu không chứng minh implementation.
6. Chốt kết quả người chơi cần thấy, phạm vi, non-goals và bằng chứng hoàn thành.

## 3. Nguồn sự thật
- Code trên `main` = implementation đã được tích hợp.
- Issue = vấn đề, phạm vi và acceptance criteria.
- PR/branch = giải pháp đang đề xuất, chưa phải sản phẩm đã tích hợp.
- Vision/GDD = ý định thiết kế, không phải bằng chứng code tồn tại.
- Test/log/build = bằng chứng cho đúng phần đã kiểm.
- `docs/WORKFLOW.md` = quy trình end-to-end duy nhất của repo.
- `docs/SESSION-LOG.md` = nhật ký bền vững về lỗi, test/playtest, quyết định và việc còn dang dở.
- `docs/SYSTEM-LIFECYCLE.md` = chuẩn thiết kế ownership, dependency và vòng đời system.
- Tài liệu dự án được liệt kê trong `docs/ai/README.md` sở hữu quy định chi tiết theo chủ đề.
- Khi tài liệu mâu thuẫn code: xác minh code và lịch sử trước; không tự đoán ý định. Báo chủ repo nếu quyết định thiết kế chưa rõ.

## 4. Cách làm
Với công việc có ý nghĩa, tuân thủ đầy đủ `docs/WORKFLOW.md`: Context Check → Objective/player journey → Predict & Plan → System Lifecycle Design khi có system/lifecycle liên quan → Concept Walk khi cần → Preview/Risk Review → Approval Matrix → Plan/Track → Implement → Verify → Reflect/Handoff → PR/Integration.
- Mọi preview phải tách lỗi chắc chắn có bằng chứng, rủi ro có điều kiện kèm điều kiện kích hoạt và cải thiện tùy chọn.
- Không phát minh vấn đề hoặc mở rộng task nhỏ thành kiến trúc giả định.
- Chọn vertical slice nhỏ nhất có thể chơi/thử được.
- Một lỗi sửa hai lần vẫn hỏng: dừng vá, nêu giả định và đề xuất log/test nhỏ để xác minh.
- Không thêm abstraction, manager, interface, autoload, event bus chỉ vì khả năng tương lai.
- Không dùng cleanup/refactor để lén mở rộng phạm vi.
- Đọc lỗi và việc còn mở trong `docs/SESSION-LOG.md` trước khi điều tra; ghi phát hiện mới trong cùng phiên làm việc.

## 5. Khi phải xin duyệt
Tuân theo Approval Matrix trong `docs/WORKFLOW.md`. Luôn xin duyệt trước khi thay đổi gameplay/player-facing behavior, kiến trúc/ownership, public contract, persisted data, network protocol, dependency mới, quyết định khó đảo ngược hoặc mở rộng scope đáng kể.
- Nếu chủ repo đã duyệt chính xác implementation đó, không hỏi lại.
- Không tự merge; chủ repo giữ quyền merge.
- Khi xin duyệt, nêu phương án, lý do, lựa chọn khác nếu đáng cân nhắc, rủi ro, phạm vi/file và cách kiểm chứng.

## 6. Kiểm chứng
Tuân theo `docs/VALIDATION.md`, `docs/GODOT-TESTING.md` và `docs/QUALITY-GATES.md`.
- Chạy validator, test và build phù hợp; exact commands nằm trong `docs/VALIDATION.md`.
- CI phải xanh trên đúng commit mới nhất trước khi bàn giao PR; kiểm tra run của chính SHA đó.
- Build pass không chứng minh gameplay đúng; CI xanh không chứng minh game vui.
- Manual acceptance cần chủ repo đánh giá phải được ghi rõ và vẫn outstanding cho đến khi có kết quả.
- Không tuyên bố đã chạy test nếu chưa chạy; không suy rộng kết quả ngoài phạm vi test.

## 7. Bàn giao
Bàn giao theo 4 mục:
1. **Đã làm:** kết quả và phạm vi thay đổi.
2. **Đã kiểm:** lệnh/test, kết quả và commit SHA.
3. **Tôi cần chơi thử:** 3–5 bước cụ thể, kết quả mong đợi và điểm cần đánh giá; ghi “Không cần” nếu không có.
4. **Chưa kiểm / cần tôi quyết:** giới hạn, rủi ro và quyết định còn mở.

## 8. Ranh giới cứng
1. Không sửa, commit, push, reset, force-push hoặc viết lại lịch sử `main`.
2. Không push thẳng `main`.
3. Không tự merge; chủ repo là người quyết định merge.
4. Không ghi đè, xóa hoặc reset thay đổi chưa được xác nhận là của AI.
5. Không thay đổi ngoài phạm vi đã thống nhất.
6. Không bàn giao PR có lỗi CI chưa giải thích.
7. Không coi PR chưa merge là implementation.
8. Không để tài liệu cố ý mô tả khác implementation đã xác minh.

## 9. Mở tài liệu nào?
Dùng bảng mapping trong `docs/ai/README.md`. Không tạo quy trình song song: `docs/WORKFLOW.md` luôn là end-to-end source of truth.

## 10. Chế độ giải thích
Mặc định làm việc trực tiếp, báo cáo ngắn. Chỉ chuyển sang chế độ dạy khi chủ repo yêu cầu “dạy tôi” hoặc “giải thích”. Khi bật: Vấn đề → trách nhiệm → luồng dữ liệu → kết quả; giải thích quyết định trước khi đưa code và để người học dự đoán khi phù hợp.

## 11. Quy tắc riêng của repo này
- Godot 4.7.2 .NET, C# và .NET 10; chi tiết ở `docs/GODOT-DEVELOPMENT.md`.
- Quy trình end-to-end và approval ở `docs/WORKFLOW.md`.
- Quy ước branch, commit và PR ở `CONTRIBUTING.md`.
- Exact validation commands ở `docs/VALIDATION.md`; manual test ở `docs/GODOT-TESTING.md`.
- Không mở PR riêng chỉ để thay đổi workflow trong prototype; giữ các hiệu chỉnh liên quan trong PR đang hoạt động trừ khi chủ repo yêu cầu khác.
