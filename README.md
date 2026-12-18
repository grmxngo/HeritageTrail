# HeritageTrail

HeritageTrail giúp người đọc tìm hiểu lịch sử, kiến trúc và văn hóa của 32 di sản, xem các chương trình của tổ chức và đăng ký quan tâm. Bộ nội dung ban đầu có 128 ảnh trong hồ sơ di sản, 49 mục thư viện và 4 đoạn phim. Thư viện có dùng lại ảnh từ các hồ sơ.

- Mở [nguồn ảnh và giấy phép](http://127.0.0.1:3200/credits) khi ứng dụng đang chạy. [Danh mục tài nguyên](shared/media-credits.csv) ghi nguồn, giấy phép và mã kiểm tra từng tệp.
- Dữ liệu khởi tạo trong [Content/Seed](backend/src/HeritageTrail.Web/Content/Seed) chỉ được nạp khi database còn trống. Bản đang sử dụng giữ các chỉnh sửa của quản trị viên.
- Cấu hình mặc định chỉ mở trên máy cục bộ. Khi triển khai công khai cần cấu hình riêng tên miền, HTTPS, tài khoản quản trị và dịch vụ lưu trữ.

## Khởi động

Cần Docker Desktop ở chế độ Linux containers, Docker Compose hỗ trợ `env_file.required` và kết nối Internet cho lần tải đầu.

~~~sh
git clone https://github.com/grmxngo/HeritageTrail.git
cd HeritageTrail
docker compose up -d --build --wait
~~~

Mở [website](http://127.0.0.1:3200) để đăng ký thành viên. [Admin](http://127.0.0.1:5382/auth/login) và [kiểm tra API](http://127.0.0.1:5382/healthz) chạy trên cùng máy. Dùng địa chỉ `127.0.0.1` nhất quán cho cookie đăng nhập.

Cơ sở dữ liệu mới chỉ có một tài khoản quản trị. Có thể đặt `HT_ADMIN_EMAIL` và `HT_ADMIN_PASSWORD` (ít nhất 12 ký tự) trước lần chạy đầu. Mặc định email là `admin@heritagetrail.local`. Nếu không đặt mật khẩu, ứng dụng sinh riêng một mật khẩu ngẫu nhiên. Để đọc mật khẩu này trên máy quản trị, chạy lệnh sau ở terminal riêng tư.

~~~sh
docker compose exec api cat /data/keys/initial-admin-password
~~~

Cất mật khẩu vào trình quản lý mật khẩu. Các biến khởi tạo không đổi mật khẩu của tài khoản đã tồn tại. Không đưa khóa, mật khẩu hay tệp môi trường lên Git.

Compose dùng tên `heritagetrail`. MongoDB chỉ truy cập được trên mạng nội bộ Docker. RustFS dùng cổng 9200 cho ảnh và 9201 cho quản trị. Dữ liệu, ảnh, thư ngoại tuyến, khóa cookie và khóa kho ảnh nằm trong volume riêng. Dùng `docker compose stop` để dừng và chạy lại lệnh khởi động để cập nhật. Giữ các volume khi nâng cấp.

GitHub Actions chạy kiểm thử và dựng ứng dụng. Chạy thủ công **Actions → CI → Run workflow** để lưu gói image Linux trong 3 ngày. Sau khi giải nén, chạy `docker load -i images.tar.gz` rồi `docker compose up -d --no-build --wait`.

## Thư mời và phản hồi của quản trị viên

Khi chưa cấu hình Gmail, API chỉ lưu thư dạng .eml trong volume mail. Chạy lệnh sau để xem danh sách.

~~~sh
docker compose exec api ls /data/mail
~~~

Để gửi thư thật, bật xác minh hai bước và [tạo mật khẩu ứng dụng Google](https://support.google.com/accounts/answer/185833). Trên Windows, tạo tệp %USERPROFILE%\Desktop\HeritageTrail-Secrets\.env.mail ngoài kho mã nguồn. Có thể đặt HT_MAIL_FILE để dùng đường dẫn khác. Điền cả hai giá trị sau.

~~~dotenv
GMAIL_ADDRESS=
GMAIL_APP_PASSWORD=
~~~

Áp dụng cấu hình mới bằng lệnh sau.

~~~sh
docker compose up -d --force-recreate api
~~~

- Nếu chạy .NET trực tiếp, đặt hai biến trong môi trường của tiến trình API. Để kiểm thử ngoại tuyến với Docker, đặt HT_MAIL_FILE trỏ tới tệp rỗng.
- API gửi từ tài khoản đã xác thực qua [Gmail SMTP với STARTTLS trên cổng 587](https://developers.google.com/workspace/gmail/imap/imap-smtp). Nếu Gmail từ chối, ứng dụng báo lỗi và không gửi lại tự động.
- Đặt HT_PUBLIC_URL thành URL website công khai trước khi dựng web và API để người nhận mở được liên kết trong thư mời. Địa chỉ 127.0.0.1 chỉ dùng trên máy cục bộ.
- Giữ mật khẩu ứng dụng ngoài Git và nhật ký. Tránh in toàn bộ cấu hình Docker khi đã nạp mật khẩu.

## Bản đồ mã nguồn

| Cần sửa | Bắt đầu từ đâu |
|---|---|
| Trang công khai, tài khoản, tìm kiếm, thư viện | [frontend/app](frontend/app) khai báo route. [frontend/src/features](frontend/src/features) chứa giao diện và xử lý theo tính năng. |
| Gọi API | [frontend/src/lib/api](frontend/src/lib/api) → [Controllers/Api](backend/src/HeritageTrail.Web/Controllers/Api) → [Application](backend/src/HeritageTrail.Web/Application) → [Infrastructure](backend/src/HeritageTrail.Web/Infrastructure). |
| Quản trị | [Controllers/Admin](backend/src/HeritageTrail.Web/Controllers/Admin) và [Views/Admin](backend/src/HeritageTrail.Web/Views/Admin) chạy bằng Razor trong API. |
| Màu, chữ, khoảng cách, chuyển động | Sửa [tokens.css](shared/brand/tokens.css). Next.js nhập trực tiếp, Razor tải qua `/brand/tokens.css`. [shared/brand](shared/brand) cũng chứa font, logo và hình minh họa. Thư mục `frontend/public/brand` do npm sao chép khi chạy hoặc build. |
| Giới hạn nhập liệu và dữ liệu dùng chung | [fields.json](shared/contracts/fields.json) quy định giới hạn từng trường. [domain.json](shared/contracts/domain.json) chứa loại chương trình, tên cookie, đường dẫn ảnh và kết quả gửi thư. API quản lý quyền và trạng thái câu hỏi trong [DomainContracts.cs](backend/src/HeritageTrail.Web/Application/Common/DomainContracts.cs). |
| Cấu hình chạy | [compose.yaml](compose.yaml) khai báo các dịch vụ. [Program.cs](backend/src/HeritageTrail.Web/Program.cs) khởi động API. [IntegrationRegistration.cs](backend/src/HeritageTrail.Web/Hosting/IntegrationRegistration.cs) chọn cách lưu ảnh và gửi thư. |

### Ảnh được lưu ở đâu?

- Ảnh mẫu nằm trong [wwwroot/images](backend/src/HeritageTrail.Web/wwwroot/images). MongoDB lưu dữ liệu nghiệp vụ và đường dẫn ảnh.
- Khi chạy Docker, API xử lý ảnh tải lên thành WebP và dùng thư viện Minio để ghi vào RustFS nội bộ qua giao thức S3. Tác vụ [storage-init](docker/storage/init-storage.sh) chạy AWS CLI một lần để tạo bucket và cho phép đọc ảnh trên `http://storage:9000`. Ứng dụng không cần tài khoản AWS.
- Khi chạy .NET trực tiếp theo hướng dẫn dưới đây, API lưu ảnh vào thư mục cục bộ và phục vụ qua `/uploads`. Swagger chỉ bật ngoài Production.

## Phát triển trên Windows

Cài .NET SDK 10.0.404 hoặc bản vá tương thích với `global.json`, Node.js 22, MongoDB 8 và Chrome. Kiểm tra `dotnet --version` tại gốc repo. Chạy `docker compose stop` trước khi dùng cùng cổng cho .NET và Next.js.

Chạy MongoDB cục bộ ở cổng 27017. Từ gốc repo, mở PowerShell thứ nhất để chạy API cùng Admin. Chế độ Staging này dùng database riêng, lưu ảnh và thư thử trên máy. Mật khẩu tự sinh nằm trong %LOCALAPPDATA%\HeritageTrail\App\keys\initial-admin-password.

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Staging'
dotnet run --no-launch-profile --project backend/src/HeritageTrail.Web --urls http://127.0.0.1:5382
```

Trong PowerShell thứ hai, chạy `npm.cmd ci` rồi `npm.cmd run dev` trong thư mục `frontend`. Để debug, gắn trình gỡ lỗi vào tiến trình API và mở DevTools cho web.

## Kiểm tra

- Từ gốc repo, chạy `dotnet test HeritageTrail.sln -c Release`. Bộ test Windows tìm mongod trong Program Files và cần cổng 27020 trống.
- Trong `frontend`, chạy `npm.cmd test` rồi `npm.cmd run build` khi đã dừng web dev.
- Khi ứng dụng đang chạy, dùng `node --test tests/navigation.browser.mjs` từ `frontend`. CI chạy thêm luồng ghi dữ liệu trên môi trường dùng một lần.
