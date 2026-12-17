# Product và gameplay planning — chuẩn dùng chung

> Với OnlineGame, `docs/PROJECT-VISION.md` sở hữu product intent; `docs/FEATURE-CATALOG.md` sở hữu feature inventory và lifecycle; `docs/PROJECT-MANAGEMENT.md` sở hữu Issue, Epic, priority và backlog. Các trạng thái trong file này không thay thế taxonomy của Feature Catalog.

## Phân biệt loại thông tin
- Vision: hướng khám phá, chưa cam kết triển khai.
- Planned: đã chọn làm, có phạm vi và acceptance criteria.
- In progress: đang triển khai trên branch/PR.
- Partial: một phần phạm vi đã được tích hợp; không mặc định là lỗi.
- Implemented: toàn bộ phạm vi đã lên default branch và có bằng chứng phù hợp.
- Deferred: chủ động hoãn, không phải Planned.
- Removed: đã quyết định bỏ.

Không gọi PR chưa merge là Implemented. Với OnlineGame, dùng chính xác định nghĩa và trạng thái trong Feature Catalog.

## Tổ chức thiết kế
Dùng các nhóm khi chúng giúp hiểu game; không bắt buộc tạo đủ mọi tài liệu:
- Foundation System: nền tảng vận hành chung của game.
- Core Loop: vòng lặp hành động chính tạo trải nghiệm cốt lõi.
- Activity Domain: nhóm hoạt động lớn của người chơi.
- Sub-loop: vòng lặp nhỏ nằm trong một hoạt động.
- Shared System: hệ thống được nhiều domain sử dụng.

Không tạo hệ thống chỉ vì sơ đồ có chỗ trống. Mỗi hệ thống cần có trách nhiệm và giá trị gameplay rõ.

## Ưu tiên
- Sắp xếp theo player journey: người chơi làm gì, nhận feedback gì, tiếp theo có quyết định nào.
- Dùng MoSCoW khi cần phân loại: Must / Should / Could / Won't for now.
- Ưu tiên gameplay-first: hành vi chơi được và feedback rõ trước kiến trúc/art không cần thiết.
- Chọn vertical slice nhỏ, có thể kiểm chứng; không mở rộng scope chỉ vì ý tưởng liên quan.
- Tách lỗi làm hỏng hành trình chính khỏi polish và ý tưởng tương lai.

## Feature contract
Feature phức tạp nên xác định mục tiêu người chơi và trigger, luồng chính/state transition/feedback, điều kiện biên, ownership/dependency, acceptance criteria, cách kiểm chứng và non-goals.
Không cần tài liệu feature riêng cho thay đổi nhỏ.

## Ý tưởng và quyết định
- Giữ ý tưởng chưa xác nhận ở Vision/Proposed, không viết như cam kết.
- Quyết định khó đảo ngược ghi ADR; khám phá có timebox ghi Spike.
- Giữ scope promise rõ trong Vision: game này sẽ KHÔNG cố trở thành điều gì.
- Khi prototype được đánh giá, chỉ promote phần đã được chấp nhận; không nhập toàn bộ prototype vào nhánh chính.
