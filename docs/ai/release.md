# Asset và phát hành — chuẩn dùng chung

> Với OnlineGame, `docs/ASSET-PIPELINE.md` sở hữu asset provenance/license/import workflow; `docs/RELEASE.md` sở hữu checklist export và phát hành. Dùng hai tài liệu đó cho quy trình cụ thể.

## Asset
Trước khi thêm asset, ghi nhận nguồn, tác giả/nhà cung cấp, license, attribution, URL/package gốc, ngày lấy và chỉnh sửa đã làm. Nếu quyền sử dụng chưa rõ, không đưa vào repo.
- Giữ source asset nếu license cho phép và có ích cho workflow.
- Không rename file vendor tùy tiện.
- Kiểm tra hình/âm trong engine, reference và import settings.
- Không suy luận license từ việc asset có thể tải miễn phí.

## Release
Release là build đã xác minh của một commit cụ thể, không đồng nghĩa PR đã merge.

Checklist phù hợp với sản phẩm:
- Xác nhận scope, version và commit.
- Không còn lỗi nghiêm trọng chưa được chấp nhận rõ ràng.
- CI xanh trên commit release.
- Chạy regression và checklist manual.
- Kiểm tra license/attribution.
- Export template đúng phiên bản engine.
- Export và chạy trên máy đích: startup, hành trình chính, input, save/config nếu có.
- Tag và tạo GitHub Release khi dùng GitHub release flow.
- Lưu artifact gắn với commit/version; ghi rõ platform và giới hạn đã biết.

Không tuyên bố release-ready nếu chỉ có build pass mà chưa chạy artifact trên nền tảng mục tiêu.
