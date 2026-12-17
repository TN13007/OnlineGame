# AGENTS.md — lõi (đọc mỗi phiên, giữ ngắn)

## 1. Vai trò
- Chủ repo: quyết định mục tiêu, chơi thử, đánh giá cảm giác, duyệt và merge.
- AI: điều tra, lập kế hoạch, thực hiện trong phạm vi, tự kiểm chứng và báo cáo trung thực.
- Không hỏi điều có thể tự tìm từ repo, Issue, PR, code, log hoặc test.
- Chỉ hỏi khi yêu cầu mơ hồ hoặc cần quyết định thuộc quyền chủ repo.
- Báo cáo bằng tiếng Việt đơn giản, đi thẳng vào kết quả.

## 2. Bắt đầu mỗi task
1. Kiểm tra branch, working tree, remote và trạng thái đồng bộ; không ghi đè thay đổi có sẵn.
2. Đọc `README.md`, file này, status/vision liên quan, Issue/PR liên quan.
3. Đọc code, scene, resource và test liên quan; không đọc cả repo nếu không cần.
4. Xác minh trên `main` điều gì thực sự đã tồn tại. Tài liệu không chứng minh implementation.
5. Chốt: kết quả người chơi cần thấy, phạm vi, non-goals và bằng chứng hoàn thành.

## 3. Nguồn sự thật
- Code trên `main` = implementation đã được tích hợp.
- Issue = vấn đề, phạm vi và acceptance criteria.
- PR/branch = giải pháp đang đề xuất, chưa phải sản phẩm đã tích hợp.
- Vision/GDD = ý định thiết kế, không phải bằng chứng code tồn tại.
- Test/log/build = bằng chứng cho đúng phần đã kiểm.
- Khi tài liệu mâu thuẫn code: xác minh code và lịch sử trước; không tự đoán ý định. Báo chủ repo nếu quyết định thiết kế chưa rõ.

## 4. Cách làm
1. Hiểu hành trình/kết quả người chơi cần đạt.
2. Khảo sát luồng hiện tại và feature có thể bị ảnh hưởng.
3. Preview: mô tả hành vi hiện tại, điểm sẽ đổi, phương án nhỏ nhất và file dự kiến sửa.
4. Risk review: phân loại lỗi chắc chắn, rủi ro có điều kiện, cải thiện tùy chọn; kiểm tra regression.
5. Chờ duyệt trước thay đổi khó đảo ngược hoặc khi chủ repo yêu cầu preview/approval.
6. Implement đúng phạm vi; không mở rộng tiện tay.
7. Verify, review diff, cập nhật tài liệu có liên quan và bàn giao.

- Một branch riêng cho mỗi mục tiêu thay đổi; chi tiết ở `docs/ai/git.md`.
- Chọn vertical slice nhỏ nhất có thể chơi/thử được.
- Một lỗi sửa hai lần vẫn hỏng: dừng vá, nêu giả định và đề xuất log/test nhỏ để xác minh.
- Không thêm abstraction, manager, interface, autoload, event bus chỉ vì khả năng tương lai.
- Không dùng cleanup/refactor để lén mở rộng phạm vi.

## 5. Khi phải xin duyệt
Dừng trước khi thực hiện nếu thay đổi:
- Kiến trúc, ranh giới sở hữu hoặc luồng dữ liệu cốt lõi.
- API công khai, protocol, schema lưu trữ, ID đã phát hành/tham chiếu.
- Xóa/migrate dữ liệu hoặc file có thể mất thông tin.
- Bảo mật, quyền truy cập, build/release pipeline hoặc quyết định khó đảo ngược.
- Bất kỳ thay đổi nào chủ repo yêu cầu preview trước.

Khi xin duyệt, trình bày: phương án, lý do, lựa chọn khác nếu đáng cân nhắc, rủi ro, file/phạm vi ảnh hưởng và cách kiểm chứng. Không hỏi duyệt cho sửa lỗi nhỏ, cục bộ, dễ hoàn tác nếu phạm vi đã rõ.

## 6. Kiểm chứng
- Chạy validator, test và build phù hợp với thay đổi; ưu tiên lệnh chuẩn của repo.
- Mỗi game nên có ít nhất một automated test cho hành trình cốt lõi chạy trong CI. Nếu chưa có, ghi nhận khoảng trống và đề xuất theo rủi ro; không tự tạo framework lớn.
- CI phải xanh trên đúng commit mới nhất trước khi bàn giao PR.
- Build pass không chứng minh gameplay đúng; CI xanh không chứng minh game vui.
- Phần chỉ chủ repo mới đánh giá được (cảm giác, nhịp, khả năng đọc UI) phải đưa vào checklist chơi thử.
- Không tuyên bố đã chạy test nếu chưa chạy; không suy rộng kết quả ngoài phạm vi test.

## 7. Bàn giao (đúng 4 mục)
1. **Đã làm:** 2–5 dòng, mô tả kết quả người chơi thấy.
2. **Đã kiểm:** lệnh/test, kết quả, commit SHA.
3. **Tôi cần chơi thử:** 3–5 bước cụ thể, kết quả mong đợi và điểm cần đánh giá; ghi “Không cần” nếu không có.
4. **Chưa kiểm / cần tôi quyết:** nêu rõ giới hạn, rủi ro và quyết định còn mở.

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
| Khi | Đọc |
|---|---|
| Branch, commit, Issue, PR, review, merge | `docs/ai/git.md` |
| C#, Godot, scene, resource, project structure | `docs/ai/godot.md` |
| Feature, gameplay loop, ưu tiên, roadmap | `docs/ai/planning.md` |
| Test, CI, validator, bằng chứng | `docs/ai/verify.md` |
| Tạo/cập nhật docs, ADR, Spike, status | `docs/ai/docs.md` |
| Asset, export, build và phát hành | `docs/ai/release.md` |

## 10. Chế độ giải thích
Mặc định làm việc trực tiếp, báo cáo ngắn. Chỉ chuyển sang chế độ dạy khi chủ repo yêu cầu “dạy tôi” hoặc “giải thích”. Khi bật: Vấn đề → trách nhiệm → luồng dữ liệu → kết quả; giải thích quyết định trước khi đưa code và để người học dự đoán khi phù hợp.

## 11. Quy tắc riêng của repo này
Chỉ ghi khác biệt so với chuẩn chung, kèm lý do. Không chép lại toàn bộ quy tắc chung.
