# HeritageTrail

Tra cứu di sản, xem lịch hoạt động và trao đổi với ban tổ chức. Thành viên có thể lưu chương trình quan tâm, đặt câu hỏi và mời bạn bè. Nhân viên quản lý nội dung và trả lời trong trang quản trị.

[Website](http://127.0.0.1:3200/) · [Đăng nhập](http://127.0.0.1:3200/login) · [Kiểm tra API và MongoDB](http://127.0.0.1:3200/backend/healthz)

Ba vai trò dùng chung trang đăng nhập. Thành viên vào **Account**, quản trị viên vào **Admin**, điều phối viên vào **My programmes**. Nếu đăng nhập từ một lời mời hoặc chương trình, bạn quay lại trang đang xem.

## Điều phối chương trình

1. Nhân viên tạo tài khoản ở [Register](http://127.0.0.1:3200/register). Quản trị viên xác nhận đúng người trong [Members](http://127.0.0.1:3200/admin/members) và chọn **Make coordinator**.
2. Trong [Programmes](http://127.0.0.1:3200/admin/events), mở một chương trình và chọn người điều phối. Tên hướng dẫn viên trên trang công khai chỉ là thông tin giới thiệu.
3. Điều phối viên đăng nhập và làm việc ở [My programmes](http://127.0.0.1:3200/coordinator). Điểm danh mở 30 phút trước giờ tập trung và kéo dài đến khi kết thúc chương trình. Nếu không có giờ tập trung riêng, hệ thống dùng giờ bắt đầu.
4. Từ giờ bắt đầu, điều phối viên hoặc quản trị viên kết thúc chương trình. Người đã điểm danh thấy **Attended** trong [Account](http://127.0.0.1:3200/account).

## Nên mở tài liệu nào?

| Việc cần làm | Mở ở đâu |
|---|---|
| Chạy hoặc kiểm tra bản demo | Làm theo hướng dẫn bên dưới. |
| Giải thích chức năng, tìm code và kiểm thử | [Hướng dẫn bảo vệ](docs/bao-ve.md) trong bản mã nguồn. |
| Sao lưu, nâng cấp hoặc khôi phục dữ liệu | [Quy trình phục hồi](docker/Recovery.md). |

## Bản trên máy có chạy được không?

Cần [Docker Desktop](https://www.docker.com/products/docker-desktop/) bản mới, ở chế độ Linux containers. Các cổng 3200 (web), 5382 (API), 9200 và 9201 (kho ảnh) phải còn trống. Chạy lệnh trong thư mục chứa [compose.yaml](compose.yaml).

~~~sh
docker compose ps -a
~~~

- `web`, `api`, `mongo` và `storage` cần ở trạng thái `healthy`. `storage-init` chuẩn bị kho ảnh một lần rồi thoát với mã `0`.
- Nếu bốn dịch vụ đang chạy, mở [kết quả tìm Việt Nam](http://127.0.0.1:3200/sites?q=VN) và chọn Huế. Kiểm tra tên, ảnh và phần lịch sử. Bước này kiểm tra cả giao diện lẫn dữ liệu.
- Nếu đã dừng bằng `docker compose stop`, chạy `docker compose start mongo storage api web` rồi kiểm tra lại. Dùng `127.0.0.1` nhất quán để giữ phiên đăng nhập.

**Giữ dữ liệu khi dừng máy.** Dùng `docker compose stop`. Lệnh `docker compose down -v` xóa cả các volume của dự án.

## Cài từ đầu bằng cách nào?

**Nếu máy đã có dữ liệu**, hãy [sao lưu cả bốn volume và thử khôi phục trên bản riêng](docker/Recovery.md) trước khi nâng cấp. Giữ nguyên tên dự án và địa chỉ kho ảnh. Dừng API cũ và chờ MongoDB sẵn sàng ghi trước khi chạy API mới. Cập nhật web cùng phiên bản rồi tải lại các tab cũ.

**Nếu cài mới**, chọn một dòng trong bảng. Gói chạy của CI chỉ chứa tài liệu vận hành và phục hồi. Để tra cứu cách triển khai, mở thư mục mã nguồn.

| Bạn đang có gì? | Lệnh trong thư mục dự án |
|---|---|
| Mã nguồn đầy đủ, có `frontend` và `backend` | `docker compose up -d --build --wait` |
| Gói chạy có `images.tar.gz` do CI tạo | `docker load -i images.tar.gz` rồi `docker compose up -d --no-build --wait` |

Gói bảo vệ có sẵn `docker/storage/media-v3.zip` (bộ ảnh và phim, khoảng 187 MB). Giữ nguyên tệp này khi giải nén gói ngoài. Bản lấy từ Git không kèm tệp này: chép tệp vào đúng chỗ đó trước khi cài mới hoặc nâng cấp từ `media-v2`. Bộ cài kiểm tra 325 tệp theo [danh mục SHA-256](shared/media-credits.json). Lần build đầu vẫn cần Internet để lấy Docker image và thư viện. Dữ liệu mẫu gồm 32 địa điểm, 11 chương trình và 49 mục thư viện. Ngày chương trình được tính lúc nhập lần đầu. Khởi động lại không dời lịch.

<details>
<summary>Vì sao vẫn cần sao lưu khi đã tắt nạp dữ liệu mẫu?</summary>

Lần chạy đầu, cơ sở dữ liệu trống còn được nạp vài thành viên, câu hỏi, tin nhắn và lượt đăng ký giả định (`Content/Seed/activity.json`) để các trang quản trị có dữ liệu xem thử. Không ai đăng nhập được bằng tài khoản mẫu, vì mật khẩu của chúng là chuỗi ngẫu nhiên không được lưu lại.

Khi API nhận `HT_SEED=None`, hệ thống vẫn kiểm tra chỉ mục, sửa liên kết danh mục (`CategoryId`) và bổ sung trường tìm kiếm còn thiếu. Chế độ mặc định còn có thể bổ sung ảnh bìa và giờ tập trung cho dữ liệu mẫu cũ chưa chỉnh sửa. Sau nâng cấp, kiểm tra lại các mục có nhãn “Country needs review”, ảnh bìa và giờ địa phương.

</details>

<details>
<summary>Đăng nhập quản trị lần đầu thế nào?</summary>

Bản cài mới dùng `admin@heritagetrail.local` nếu chưa đặt `HT_ADMIN_EMAIL`. Có thể đặt `HT_ADMIN_PASSWORD` từ 12 ký tự trước lần nhập đầu tiên. Nếu hệ thống tự sinh mật khẩu, chỉ xem ở cửa sổ riêng bằng `docker compose exec -T api cat /data/keys/initial-admin-password`. Không chiếu lệnh này khi bảo vệ.

Đổi biến môi trường không thay mật khẩu tài khoản hiện có. Thành viên tự tạo tài khoản ở [Register](http://127.0.0.1:3200/register).

</details>

<details>
<summary>Website không lên hoặc ảnh không hiện thì kiểm tra gì?</summary>

| Dấu hiệu | Kiểm tra trước |
|---|---|
| Không mở được trang | `docker compose logs --tail 50 web api`. Mở `/healthz` trên cổng 5382 và kiểm tra `status: ok`. |
| Lệnh cài dừng ngay ở `storage-init` | `docker compose logs --tail 50 storage-init`. Thường là thiếu `docker/storage/media-v3.zip`. Chép tệp vào rồi chạy lại lệnh cài. |
| Có nội dung nhưng mất ảnh | `docker compose logs --tail 50 storage storage-init`. Kiểm tra lần tải đầu và `HT_S3_PUBLIC`. Nếu tải bị ngắt, khôi phục kết nối rồi chạy lại lệnh cài tương ứng. |
| Gặp HTTP 429 | Đợi theo `Retry-After`. Không tự gửi lại thao tác lưu khi chưa rõ kết quả. |
| Lưu gặp HTTP 409 | Giữ nội dung vừa nhập, mở lại bản mới nhất rồi đối chiếu trước khi lưu. |

</details>

<details>
<summary>Khi nào thư mời có thể đến người nhận?</summary>

API dùng Gmail SMTP với STARTTLS trên cổng 587. Tạo [mật khẩu ứng dụng](https://support.google.com/accounts/answer/185833) và lưu `GMAIL_ADDRESS` cùng `GMAIL_APP_PASSWORD` trong tệp riêng bên ngoài mã nguồn. Đặt `HT_MAIL_FILE` trỏ đến tệp đó trước khi chạy Compose. Nếu không đặt, Compose chỉ tìm `.env.mail` cạnh `compose.yaml`. Không đóng gói tệp chứa thông tin đăng nhập. Sau khi thay đổi cấu hình, tạo lại API bằng `docker compose up -d --no-deps --force-recreate --wait api`.

Thiếu cả hai giá trị thì lời mời và yêu cầu đặt lại mật khẩu trả 503. Cấu hình dở dang có thể chặn API khởi động. Phản hồi của quản trị viên vẫn được lưu trong tài khoản nếu email thông báo thất bại.

Để người ngoài mở được liên kết, cần địa chỉ truy cập công khai. Đặt `HT_PUBLIC_URL` và `HT_S3_PUBLIC` trước khi build, dùng HTTPS và chỉ cho phép đọc các tệp công khai. Giữ MongoDB và bảng điều khiển RustFS trong mạng riêng. Ảnh tải lên mới dùng `/images/uploads/<khóa>.webp` qua API. Ảnh cũ và tác vụ dọn ảnh cũ có URL tuyệt đối cần giữ đúng `HT_S3_PUBLIC` gốc. Khi đổi tên miền, cấu hình lại `HT_PUBLIC_URL` và build lại web để liên kết mời và sitemap trỏ đúng địa chỉ.

</details>
