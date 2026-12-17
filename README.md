# Workflow Kit cho AI-assisted game development

Bộ quy trình dùng chung cho các repo game, đặc biệt phù hợp với Godot C#.

## Cách dùng

1. Sao chép `AGENTS.md`, `CLAUDE.md` và thư mục `docs/` vào thư mục gốc repo.
2. Nếu repo đã có các file cùng tên, **không ghi đè ngay**. So sánh và hợp nhất quy tắc riêng trước.
3. Đọc `AGENTS.md`, sau đó chỉ mở tài liệu trong `docs/ai/` khi task cần.
4. Chỉnh mục 10 trong `AGENTS.md` cho khác biệt thực sự của repo.

Không cần installer, package, Python hay dependency bổ sung.

## Cấu trúc

```text
repo/
├── AGENTS.md
├── CLAUDE.md
└── docs/
    └── ai/
        ├── docs.md
        ├── git.md
        ├── godot.md
        ├── planning.md
        ├── release.md
        └── verify.md
```

## Nguyên tắc sử dụng

- Bộ kit là chuẩn chung, không phải lý do để tạo thêm tài liệu hoặc kiến trúc không cần thiết.
- Repo chỉ tạo tài liệu khi có trách nhiệm thực tế cần quản lý.
- Quy tắc riêng của repo đặt ở mục 10 `AGENTS.md` hoặc tài liệu repo phù hợp.
- Khi chuẩn chung thay đổi, cập nhật bộ kit gốc rồi chủ động hợp nhất vào từng repo. Không ghi đè mù.
- Các quy định trong kit không thay thế GitHub ruleset, CI hay kiểm thử thực tế.
