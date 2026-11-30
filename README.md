# MacLike – giao diện kiểu macOS cho Windows 10

Biến Windows 10 thành giao diện giống macOS: Dock, thanh menu trên cùng, Spotlight và một bảng tinh chỉnh hệ thống. Không cần quyền admin, không sửa file hệ thống, mọi thay đổi đều hoàn tác được.

## Tải về & cài đặt

1. Vào [**Releases**](https://github.com/haikd3bnc/maclike-win/releases/latest) → tải **`MacLikeSetup.exe`**.
2. Chạy file. Nếu Windows SmartScreen cảnh báo (file chưa ký số) → **More info** → **Run anyway**.
3. Sau khi cài, MacLike tự chạy và mở cửa sổ Tuỳ chỉnh. Bấm **Áp dụng giao diện sáng/tối** để áp dụng trọn bộ.

## Tính năng

| Thành phần | Có gì |
|---|---|
| **Dock** | Icon phóng to khi rê chuột, chấm báo app đang mở, nảy khi mở app, kéo thả để ghim, chuột phải để gỡ/dời/thoát, Thùng rác, tự ẩn, tự ẩn khi chơi game/xem phim toàn màn hình |
| **Thanh menu** | Nền kính mờ, menu hệ thống (Ngủ/Khởi động lại/Tắt máy/Khoá), tên app đang dùng, menu Tệp/Sửa/Cửa sổ thao tác trên app đó, pin, Wi‑Fi, âm lượng (lăn chuột), Trung tâm điều khiển, đồng hồ tiếng Việt |
| **Spotlight** (`Alt+Space`) | Tìm app, trang Cài đặt, thư mục, file (Desktop/Tài liệu/Tải về); gõ không dấu vẫn ra; tính nhanh `12*3+5`; tìm trên web |
| **Tinh chỉnh hệ thống** | Ẩn taskbar Windows, chế độ sáng/tối, màu nhấn xanh macOS, hình nền kiểu macOS, làm mượt phông chữ, con trỏ chuột macOS (đen/trắng, 3 cỡ), tự khởi động |

## Gỡ cài đặt

Settings → Apps → **MacLike** → Uninstall. Taskbar Windows sẽ hiện lại. Hoặc trong MacLike: *Tuỳ chỉnh → Chung → Khôi phục giao diện Windows*.

Nếu taskbar không hiện lại vì lý do nào đó: chuột phải biểu tượng MacLike ở khay hệ thống → **Tạm hiện lại taskbar Windows**, hoặc mở Task Manager → khởi động lại *Windows Explorer*.

## Build từ mã nguồn

Yêu cầu .NET 8 SDK trên Windows.

```powershell
dotnet run --project src/MacLike
```

Mỗi lần đẩy code lên nhánh `main`, GitHub Actions tự build và tạo bản phát hành mới kèm `MacLikeSetup.exe` (xem `.github/workflows/build.yml`, bộ cài dùng Inno Setup trong `installer/`).

## Cấu trúc

```
src/MacLike/
  App.xaml(.cs)          Khởi động, khay hệ thống, phím tắt, ẩn taskbar
  DockWindow             Dock
  MenuBarWindow          Thanh menu trên cùng
  SpotlightWindow        Spotlight
  SettingsWindow         Cửa sổ Tuỳ chỉnh
  SystemTweaks.cs        Registry: chế độ tối, màu nhấn, hình nền, con trỏ…
  AppBarHelper.cs        Chừa chỗ màn hình + tự ẩn khi có app toàn màn hình
  Native.cs              Win32 API
installer/MacLike.iss    Script bộ cài
```

## Ghi công

Bộ con trỏ chuột macOS lấy từ dự án mã nguồn mở [ful1e5/apple_cursor](https://github.com/ful1e5/apple_cursor) (giấy phép GPL‑3.0), được tải về khi build và đặt trong thư mục `Cursors` kèm giấy phép gốc.
