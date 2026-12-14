# HeritageTrail

## Chạy demo trên máy mới

Mở Docker Desktop ở chế độ Linux containers. Cần Git, PowerShell (Windows PowerShell 5.1 hoặc PowerShell 7), Docker Compose v2 trở lên và kết nối Internet cho lần tải đầu. Từ thư mục chứa bản clone, chạy trong PowerShell.

```powershell
git clone https://github.com/grmxngo/HeritageTrail.git
Set-Location HeritageTrail
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\demo.ps1
```

Trên máy dùng PowerShell 7 có thể chạy `pwsh -NoProfile -File ./demo.ps1`. Nếu dùng gói từ GitHub Actions, giải nén, chạy `docker load -i images.tar.gz` rồi chạy cùng lệnh demo trong thư mục gói.

| Nơi mở | Cách dùng |
|---|---|
| [Website](http://127.0.0.1:3200) | Thành viên mẫu dùng `demo@heritagetrail.local` và `Demo123!`. |
| [Admin](http://127.0.0.1:5382/auth/login) | Mở cửa sổ riêng tư, dùng `admin@heritagetrail.local` và `Admin123!`. |
| [Hộp thư thử](http://127.0.0.1:8225) | Xem thư mời và phản hồi trong Mailpit. |
| [Kiểm tra API](http://127.0.0.1:5382/healthz) | Kiểm tra kết nối MongoDB. |

Demo chỉ dành cho máy cá nhân. Các cổng 3200, 5382, 27218, 8225, 1225, 9200 và 9201 cần còn trống. Nếu bản cũ đang chạy, dừng đúng dự án đó trước. Luôn dùng địa chỉ 127.0.0.1 cho web và Admin.

Lần đầu, script tạo `.env.demo` cục bộ, chuẩn bị kho ảnh và nạp nội dung mẫu vào dự án Compose `heritagetrail-demo`. Giữ tệp này cùng dữ liệu trên máy. Ảnh mẫu đi kèm ứng dụng. Ảnh Admin tải lên nằm trong RustFS, còn MongoDB lưu đường dẫn. Sao lưu cả hai cùng thời điểm khi cần khôi phục.

Dùng `./demo.ps1 ps` để xem trạng thái, `./demo.ps1 stop` để dừng và chạy lại lệnh demo để mở. Nếu bị gián đoạn khi khởi tạo, khắc phục nguyên nhân rồi chạy lại. Lần chạy sau giữ nội dung đã sửa. Không xóa volume để cập nhật ứng dụng.

## Phát triển trên Windows

Cài .NET SDK 10.0.404 hoặc bản vá tương thích với `global.json`, Node.js 22, MongoDB 8 và Chrome. Kiểm tra `dotnet --version` tại gốc repo. SDK cũng có thể nằm ở `../tools/dotnet`. Dừng demo trước khi chạy trực tiếp trên cùng cổng.

Chạy MongoDB cục bộ ở cổng 27017. Từ gốc repo, mở PowerShell thứ nhất để chạy API cùng Admin. Chế độ Staging này dùng database riêng, lưu ảnh và thư thử trên máy.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Staging'
$env:HT_DEMO_SEED = 'true'
dotnet run --no-launch-profile --project backend/src/HeritageTrail.Web --urls http://127.0.0.1:5382
```

Trong PowerShell thứ hai, chạy `npm.cmd ci` rồi `npm.cmd run dev` trong thư mục `frontend`. Để debug, gắn trình gỡ lỗi vào tiến trình API và mở DevTools cho web.

## Kiểm tra

- Từ gốc repo, chạy `dotnet test HeritageTrail.sln -c Release`. Bộ test Windows tìm mongod trong Program Files và cần cổng 27020 trống.
- Trong `frontend`, chạy `npm.cmd test` rồi `npm.cmd run build` khi đã dừng web dev.
- Khi demo đang chạy, dùng `node --test tests/navigation.browser.mjs` từ `frontend`. CI chạy thêm luồng ghi dữ liệu trên môi trường dùng một lần.
