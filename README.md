# HeritageTrail

HeritageTrail giúp người đọc tìm hiểu lịch sử, kiến trúc và văn hóa của 32 di sản, xem các chương trình của tổ chức và đăng ký quan tâm. Bản demo có 128 ảnh trong hồ sơ di sản, 49 mục thư viện và 4 đoạn phim. Thư viện có dùng lại ảnh từ các hồ sơ.

- Mở [nguồn ảnh và giấy phép](http://127.0.0.1:3200/credits) khi demo đang chạy. [Danh mục tài nguyên](shared/media-credits.csv) ghi nguồn, giấy phép và mã kiểm tra từng tệp.
- Dữ liệu khởi tạo trong [Content/Seed](backend/src/HeritageTrail.Web/Content/Seed) chỉ được nạp khi database còn trống. Bản đang sử dụng giữ các chỉnh sửa của quản trị viên.
- Website và tài khoản mẫu dùng cho môi trường cục bộ. Khi triển khai công khai cần cấu hình riêng tên miền, HTTPS, tài khoản quản trị và dịch vụ lưu trữ.

## Chạy demo trên máy mới

Mở Docker Desktop ở chế độ Linux containers. Cần Git, Docker Compose hỗ trợ `env_file.required` và kết nối Internet cho lần tải đầu. Chạy trong terminal.

```sh
git clone https://github.com/grmxngo/HeritageTrail.git
cd HeritageTrail
docker compose up -d --build --wait
```

Mỗi lần kiểm tra trên GitHub Actions đều dựng và xác minh gói Docker. Để lưu gói trong 3 ngày, chọn **Actions → Review → Run workflow** khi tài khoản còn dung lượng. Sau khi giải nén, chạy `docker load -i images.tar.gz` rồi `docker compose up -d --no-build --wait` trong thư mục gói.

| Nơi mở | Cách dùng |
|---|---|
| [Website](http://127.0.0.1:3200) | Thành viên mẫu dùng `demo@heritagetrail.local` và `Demo123!`. |
| [Admin](http://127.0.0.1:5382/auth/login) | Mở cửa sổ riêng tư, dùng `admin@heritagetrail.local` và `Admin123!`. |
| [Hộp thư thử](http://127.0.0.1:8225) | Xem thư mời và phản hồi trong Mailpit. |
| [Kiểm tra API](http://127.0.0.1:5382/healthz) | Kiểm tra kết nối MongoDB. |

Demo chỉ dành cho máy cá nhân. Các cổng 3200, 5382, 27218, 8225, 1225, 9200 và 9201 cần còn trống. Nếu bản cũ đang chạy, dừng đúng dự án đó trước. Luôn dùng địa chỉ 127.0.0.1 cho web và Admin.

Compose dùng dự án `heritagetrail-demo`. Lần đầu, kho ảnh tự tạo khóa riêng trong volume `storage-key`. Máy mới không cần tạo tệp cấu hình. Không đưa `.env.demo` hay khóa cục bộ lên Git. Giữ bản sao khóa ở nơi riêng tư. Ảnh mẫu đi kèm ứng dụng. Ảnh Admin tải lên nằm trong RustFS, còn MongoDB lưu đường dẫn. Sao lưu dữ liệu, kho ảnh và khóa cùng thời điểm.

Dùng `docker compose ps` để xem trạng thái, `docker compose stop` để dừng và chạy lại lệnh mở ở trên để cập nhật. Nếu bị gián đoạn khi khởi tạo, khắc phục nguyên nhân rồi chạy lại. Lần chạy sau giữ nội dung đã sửa. Không xóa volume để cập nhật ứng dụng.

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
