# HeritageTrail · Hướng dẫn bảo vệ

## Demo nhanh trên dữ liệu mẫu

1. Mở [Heritage Sites](http://127.0.0.1:3200/sites), nhập `VN`, chọn Huế và chỉ ra vị trí, lịch sử, kiến trúc, văn hóa.
2. Mở [Angkor Wat](http://127.0.0.1:3200/sites/angkor-wat), đi theo liên kết đến chương trình rồi đối chiếu giờ tập trung và giờ bắt đầu.
3. Đăng nhập bằng tài khoản quản trị và mở [danh sách địa điểm của quản trị viên](http://127.0.0.1:3200/admin/sites) để chỉ ra nơi cập nhật nội dung.

## 1. Ai được làm gì?

| Người dùng | Quyền | Cách kiểm tra |
|---|---|---|
| Khách | Xem nội dung, tìm kiếm, gửi liên hệ và tạo tài khoản. | Mở [Contact](http://127.0.0.1:3200/contact) trong cửa sổ riêng tư. API [tài khoản](http://127.0.0.1:3200/backend/api/v1/account) trả 401 khi chưa đăng nhập. |
| Thành viên | Lưu hoặc rút quan tâm, gửi lời mời, đặt câu hỏi và đọc phản hồi. | [Account](http://127.0.0.1:3200/account) lấy dữ liệu theo ID trong phiên. [AccountApiController](../backend/src/HeritageTrail.Web/Controllers/Api/AccountApiController.cs) yêu cầu đăng nhập. |
| Điều phối viên | Điểm danh và kết thúc chương trình được giao. | [My programmes](http://127.0.0.1:3200/coordinator) kiểm tra vai trò. [ProgrammeOperations](../backend/src/HeritageTrail.Web/Application/Events/ProgrammeOperations.cs) kiểm tra người phụ trách mỗi lần ghi. |
| Quản trị viên | Quản lý nội dung và thành viên, phân công điều phối viên, kết thúc chương trình khi điều phối viên vắng. | Mở [Admin](http://127.0.0.1:3200/admin) khi chưa đăng nhập. [AdminControllerBase](../backend/src/HeritageTrail.Web/Controllers/Admin/AdminControllerBase.cs) kiểm tra vai trò `admin` ở máy chủ. |

**Vì sao tách điều phối viên?** Đây là phần mở rộng cho nghiệp vụ tại hiện trường. Điều phối viên chỉ cần danh sách điểm danh của đoàn mình. Quyền xuất bản vẫn thuộc quản trị viên. Mỗi lần điểm danh là một lần ghi riêng, nên có người đăng ký thêm cũng không chặn việc điểm danh. [Kiểm thử nghiệp vụ](../backend/tests/HeritageTrail.Tests/ProgrammeOperationsTests.cs) có cả trường hợp có người đăng ký thêm giữa lúc điểm danh và trường hợp kết thúc trước giờ.

**Liên hệ và câu hỏi khác nhau ở đâu?** [Contact](../backend/src/HeritageTrail.Web/Application/Contact/ContactService.cs) lưu thư vào `contactMessages`. [Account](../backend/src/HeritageTrail.Web/Application/Accounts/AccountService.cs) lưu câu hỏi vào `queries` theo tài khoản. Thành viên đọc câu trả lời trong Account. Xem [kiểm thử câu hỏi và phản hồi](../backend/tests/HeritageTrail.Tests/MemberQueryTests.cs).

**Máy chủ nhận diện người dùng thế nào?** [AuthService](../backend/src/HeritageTrail.Web/Application/Authentication/AuthService.cs) kiểm tra mật khẩu bằng hàm xác minh bản băm. [MemberSession](../backend/src/HeritageTrail.Web/Hosting/Authentication/MemberSession.cs) lưu định danh và vai trò trong cookie được bảo vệ. Ẩn nút trên giao diện không đủ để phân quyền.

## 2. Khi mở một địa điểm, dữ liệu đi qua đâu?

| Phần | Trách nhiệm | Mở tệp nào? |
|---|---|---|
| `frontend/app` | Next.js ghép nội dung theo địa chỉ trang. | [Danh sách](../frontend/app/sites/page.tsx) và [trang chi tiết](../frontend/app/sites/%5Bslug%5D/page.tsx) |
| `frontend/src` | React hiển thị từng phần. Lớp gọi API gửi yêu cầu và nhận JSON. | [SiteStory](../frontend/src/features/sites/components/SiteStory.tsx) và [fetchGuide](../frontend/src/lib/api/index.ts) |
| `backend/src` | ASP.NET Core nhận yêu cầu, xử lý quy tắc và truy vấn MongoDB. Trang quản trị dùng Razor. | [SitesApiController](../backend/src/HeritageTrail.Web/Controllers/Api/SitesApiController.cs) → [SitesService](../backend/src/HeritageTrail.Web/Application/Sites/SitesService.cs) → [MongoContext](../backend/src/HeritageTrail.Web/Infrastructure/Persistence/MongoContext.cs) · [Razor](../backend/src/HeritageTrail.Web/Views/Admin) |
| `shared` | Chia sẻ giới hạn trường, quy ước dữ liệu và nhận diện giữa hai giao diện. | [Hợp đồng dữ liệu](../shared/contracts) và [màu, chữ, khoảng cách](../shared/brand/tokens.css) |
| `docker` | Chạy web, API, MongoDB và RustFS. MongoDB lưu bản ghi và đường dẫn. RustFS lưu tệp. | [Compose](../compose.yaml) và [cách API đọc ảnh, phim](../backend/src/HeritageTrail.Web/Hosting/CatalogueMedia.cs) |

**Tự đối chiếu.** So sánh trang Angkor Wat với [JSON của cùng địa điểm](http://127.0.0.1:3200/backend/api/v1/sites/angkor-wat?guide=true). Trường `site` là địa điểm, `events` là hoạt động tại đó, `related` là tối đa ba gợi ý cùng loại. Ảnh liên quan trong Gallery được tải riêng. Trình duyệt dùng đường dẫn `/backend`. Khi dựng trang trên máy chủ, Next.js gọi thẳng API.

<details>
<summary>Vì sao đặt tên và chia tệp như vậy?</summary>

| Câu hỏi | Quy ước và lý do |
|---|---|
| Khi nào dùng tên nào cho chương trình? | Trong code dùng `Event`, cùng tên với đường dẫn API `/api/v1/events`. Giao diện dùng “Programme” theo đề bài. Giữ khóa `programmeTypes` và tệp nhập mẫu `programmes.json` để đọc được dữ liệu sẵn có. |
| Tìm code giao diện ở đâu? | Mở `app` theo URL rồi vào `src/features` theo chức năng. Component dùng PascalCase như [ProgrammeList](../frontend/src/features/events/components/ProgrammeList.tsx), CSS riêng dùng cùng tên. Hàm hỗ trợ dùng tên tệp như [event-time.ts](../frontend/src/features/events/lib/event-time.ts). Hook bắt đầu bằng `use`. |
| Vì sao tách lời mời? | `SitesService` chỉ đọc địa điểm và lịch. [InvitationService](../backend/src/HeritageTrail.Web/Application/Sites/InvitationService.cs) kiểm tra tài khoản, chống gửi lặp và lưu kết quả gửi thư. Thay nhà cung cấp email không đòi hỏi sửa truy vấn địa điểm. |
| “Query” có nghĩa gì? | [MemberQuery](../backend/src/HeritageTrail.Web/Models/Entities/MemberQuery.cs) là câu hỏi của thành viên. Collection vẫn là `queries`. Trường tìm kiếm thành viên `Query` chỉ chứa từ khóa. |
| Đọc tên bài kiểm thử thế nào? | Tệp C# gom theo nghiệp vụ, các công cụ dùng chung nằm trong [Support](../backend/tests/HeritageTrail.Tests/Support). Tên có ba phần `ThaoTác_TìnhHuống_KếtQuả`. Ví dụ `SetInterest_AnonymousUser_ReturnsJson401` kiểm tra khách chưa đăng nhập nhận lỗi 401 dạng JSON. |

</details>

## 3. Vì sao giao diện được chia như vậy?

- **Tìm nhanh hay khám phá?** Heritage Sites cho phép tìm và lọc. [Explore](../frontend/app/explore/page.tsx) nhóm theo loại và dành một mục cho địa điểm liên kết với tổ chức. [SiteSearch](../backend/src/HeritageTrail.Web/Application/Sites/SiteSearch.cs) nhận diện tên hoặc mã nước trước khi tìm văn bản. Thử `VN`, `Vietnam` và `Việt Nam`.
- **Điều gì giữ các trang nhất quán?** [Thanh điều hướng](../frontend/src/components/layout/Nav.tsx), thẻ địa điểm và các tiêu đề nội dung được dùng lại. Thu nhỏ cửa sổ, mở menu bằng bàn phím rồi nhấn Escape. Kiểm tra tiêu điểm và khả năng đọc ở mức phóng to 200%.
- **Nhân viên sửa được gì?** Biểu mẫu quản trị lưu nội dung và ảnh bìa của từng địa điểm. [Bốn địa điểm trên trang chủ](../frontend/src/features/home/featured.json) và [mô tả ảnh gốc](../frontend/src/features/sites/catalogue-photos.json) vẫn nằm trong mã nguồn.
- **Sửa được những mục nào?** Địa điểm, chương trình, danh mục và ảnh trong Gallery đều có thêm, sửa, xóa. Sáu trang About chỉ sửa chữ và đổi ảnh. Đổi tên danh mục thì mọi địa điểm thuộc danh mục đó đổi theo, xem `RenameAsync` trong [AdminCategoriesService](../backend/src/HeritageTrail.Web/Application/Sites/AdminCategoriesService.cs). Đổi thông tin liên hệ ở mục Contact details.
- **Quản trị viên làm gì với thành viên?** Tìm, lọc, mở từng người để xem hồ sơ, chương trình, câu hỏi và lời mời, rồi khóa hoặc mở khóa. Người bị khóa mất phiên ngay ở lần tải tiếp theo và đọc được lý do khi đăng nhập, dữ liệu vẫn giữ. Không có xóa hẳn, vì câu hỏi và lời mời sẽ mất chủ. Xem [AdminMembersService](../backend/src/HeritageTrail.Web/Application/Accounts/AdminMembersService.cs).
- **Vào trang quản trị thì xem gì trước?** [Dashboard](../backend/src/HeritageTrail.Web/Views/Admin/Dashboard/Index.cshtml) hiện câu hỏi chờ trả lời, tin nhắn và chương trình sắp tới. Menu chia ba nhóm: Inbox, Content, People.

## 4. Nếu hai người cùng thao tác hoặc có sự cố thì sao?

| Câu hỏi | Quy tắc thực tế | Bằng chứng |
|---|---|---|
| Bấm quan tâm hai lần có tạo hai lượt? | Mỗi cặp thành viên và chương trình là duy nhất. API nhận trạng thái mong muốn. Thao tác này chỉ ghi nhận quan tâm, không giữ chỗ hay thu tiền. | [EventsService](../backend/src/HeritageTrail.Web/Application/Events/EventsService.cs) · [EventInterestTests](../backend/tests/HeritageTrail.Tests/EventInterestTests.cs) |
| Lịch đổi khi đang mở trang? | API đối chiếu giờ và phiên bản lịch. Có giờ tập trung thì đóng đăng ký lúc tập trung, còn lại dùng giờ bắt đầu. | [InterestButton](../frontend/src/features/events/components/InterestButton.tsx) · [kiểm thử đổi lịch](../frontend/tests/publishing.browser.mjs) |
| Hai quản trị viên cùng sửa? | Khi lưu, máy chủ kiểm tra `revision`. Biểu mẫu cũ có thể nhận 409 để người sửa đối chiếu trước khi gửi lại. | [EditRevision](../backend/src/HeritageTrail.Web/Application/Common/EditRevision.cs) · [RevisionTests](../backend/tests/HeritageTrail.Tests/RevisionTests.cs) |
| Đổi tên hay xóa địa điểm? | Đổi tên vẫn giữ đường dẫn. Hệ thống chặn xóa nếu còn chương trình tại đó. Khi được phép xóa, các thay đổi MongoDB đi cùng giao dịch. Tệp trong kho được dọn riêng và có thể thử lại. | [AdminSitesService](../backend/src/HeritageTrail.Web/Application/Sites/AdminSitesService.cs) · [DeletionRecoveryTests](../backend/tests/HeritageTrail.Tests/DeletionRecoveryTests.cs) |
| Ảnh hỏng có được xuất bản? | API kiểm tra tệp và ảnh thu nhỏ trước khi lưu. Nếu kho ảnh gặp lỗi sau đó, giao diện có trạng thái ảnh không khả dụng. | [PublicationMedia](../backend/src/HeritageTrail.Web/Application/Media/PublicationMedia.cs) · [PublicationImage](../frontend/src/components/ui/PublicationImage.tsx) |
| Email lỗi có mất câu trả lời? | Quản trị viên lưu câu trả lời vào tài khoản trước khi gửi thông báo. Lời mời có trạng thái gửi riêng. Đăng nhập lại không tự gửi thư. | [AdminQueriesService](../backend/src/HeritageTrail.Web/Application/Accounts/AdminQueriesService.cs) · [InvitationTests](../backend/tests/HeritageTrail.Tests/InvitationTests.cs) |
| Vì sao web cần xử lý tín hiệu dừng? | [Máy chủ web](../frontend/server.mjs) tự mở cổng HTTP. Khi Docker yêu cầu dừng, web ngừng nhận kết nối mới, chờ yêu cầu đang xử lý kết thúc rồi đóng Next.js. Nếu Docker buộc phải tắt web (mã 137), công cụ sao lưu từ chối tạo bản sao. | [Điều kiện sao lưu](../docker/recovery.py) · [Thử khôi phục](../frontend/tests/recovery.mjs) |
| Quá nhiều yêu cầu? | Mỗi IP kết nối API có 600 lượt GET/HEAD và 100 lượt cho phương thức khác mỗi phút. Khách qua cùng máy chủ web có thể dùng chung hạn mức. Khi nhận 429, xem `Retry-After`. | [ServiceRegistration](../backend/src/HeritageTrail.Web/Hosting/ServiceRegistration.cs) · [RateLimitTests](../backend/tests/HeritageTrail.Tests/RateLimitTests.cs) |

**Vì sao đăng ký đóng sớm hơn giờ bắt đầu?** Mở [lịch Angkor](http://127.0.0.1:3200/events/temple-walk-angkor) và [trạng thái từ API](http://127.0.0.1:3200/backend/api/v1/events/temple-walk-angkor/interest). Trong lịch mẫu, đoàn tập trung lúc 06:45 và khởi hành lúc 07:00 tại Campuchia. Hạn đăng ký là 06:45. API dùng UTC nên cần cộng 7 giờ khi đối chiếu. Khi lưu, [API](../backend/src/HeritageTrail.Web/Controllers/Api/EventsApiController.cs) yêu cầu cả `interested`, `startDate`, `registrationClosesAt` và `attendanceVersion`. Thiếu phiên bản hoặc lịch đã đổi thì yêu cầu bị từ chối.

**Nếu đổi tài khoản khi đang soạn lời mời?** [Hàm gửi lời mời](../frontend/src/lib/api/index.ts) gửi `email`, `expectedMemberId` và `operationId`. [InvitationService](../backend/src/HeritageTrail.Web/Application/Sites/InvitationService.cs) đối chiếu tài khoản với phiên đăng nhập và dùng mã thao tác để nhận biết yêu cầu lặp. Hết phiên trả 401. Đổi tài khoản trả 409 trước khi gửi. Sau đăng nhập, người dùng phải tự bấm gửi.

## 5. Làm sao kiểm chứng mà không ảnh hưởng bản demo?

| Mục tiêu | Cách kiểm tra |
|---|---|
| Chỉ xem hệ thống đang chạy | Làm theo [README](../README.md). Xem các trang và JSON ở trên. Không cần lưu biểu mẫu. |
| Kiểm tra quy tắc phía máy chủ | Tại thư mục gốc, chạy `dotnet test HeritageTrail.sln -c Release`. Trên Windows, [bộ kiểm thử](../backend/tests/HeritageTrail.Tests/Support/TestAppFactory.cs) cần .NET SDK theo [global.json](../global.json), cổng 27020 trống và `mongod` trong PATH hoặc đường dẫn được đặt qua `HT_TEST_MONGOD`. Khi dùng MongoDB thử nghiệm riêng như CI, đặt `HT_TEST_MONGO_SERVICE=1` với replica set `test` ở cổng 27020. |
| Kiểm tra giao diện | Trong `frontend`, dùng Node.js `^22.15.0` hoặc `>=23.5.0` theo [package.json](../frontend/package.json). Chạy `npm ci`, `npm test` rồi `npm run build`. [Bộ điều hướng](../frontend/tests/navigation.browser.mjs) dùng `CHROME_PATH` nếu đã đặt, sau đó ưu tiên Chromium cài bằng `npx playwright install chromium` và dùng Chrome nếu thiếu Chromium. |
| Thử ghi, xóa, hết hạn mức hoặc phục hồi | Dùng môi trường tách biệt như [CI](../.github/workflows/ci.yml). [Bài thử giới hạn](../frontend/tests/rate-limit.stack.mjs) cố ý dùng hết hạn mức. [Bài thử phục hồi](../docker/Recovery.md) dừng dịch vụ thử nghiệm và khôi phục dữ liệu. |

**Cần kiểm tra cách nâng cấp dữ liệu?** [SeedService](../backend/src/HeritageTrail.Web/Infrastructure/Persistence/SeedService.cs) gọi `EnsureIndexesAsync` trước khi xét chế độ nạp mẫu. Xem `RepairCategoryLinksAsync` trong MongoContext để giải thích vì sao địa điểm cũ có thêm `CategoryId`.

**Giới hạn khi trình bày.** Ảnh địa điểm không chứng minh một chương trình đã diễn ra. Email được máy chủ chấp nhận chưa chứng minh người nhận đã đọc hoặc nhận thư. MongoDB chạy một nút hỗ trợ giao dịch nhưng không tự chuyển sang máy khác khi máy chủ hỏng.

<details>
<summary>Nếu cần đo độ bao phủ hoặc hiệu năng</summary>

Chạy từ thư mục gốc, trên môi trường thử nghiệm. Coverlet đo C# và loại trừ Razor. c8 đo TypeScript trong `app` và `src`. Lighthouse cần Chrome. So sánh trung vị ba lượt trên cùng trang, cùng điều kiện tải.

~~~sh
dotnet test HeritageTrail.sln -c Release --collect:"XPlat Code Coverage" -- DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.Include='[HeritageTrail.Web]*' DataCollectionRunSettings.DataCollectors.DataCollector.Configuration.ExcludeByFile='**/*.cshtml'
npm exec --yes --package=lighthouse@13.9.0 -- lighthouse http://127.0.0.1:3200/ --chrome-flags="--headless=new" --only-categories=performance,accessibility,best-practices,seo --output=html --output-path=../heritage-audit.html
cd frontend
npm ci
npm exec --yes --package=c8@10.1.3 -- c8 --all --include 'src/**/*.ts' --include 'src/**/*.tsx' --include 'app/**/*.ts' --include 'app/**/*.tsx' --reporter=text-summary --reporter=html node --import tsx --test tests/*.test.mjs
~~~

</details>

## Các quyết định sửa ngày 22/12/2026

- **Vì sao trang chủ không còn hai liên kết trong ảnh bìa?** Chúng dẫn tới đúng hai mục nằm ngay bên dưới. Ảnh bìa giờ chỉ có một nút chính, "Browse all sites".
- **Vì sao địa điểm nổi bật không trùng chương trình?** Trước đây Angkor và Petra hiện hai lần trên cùng trang chủ. [Trang chủ](../frontend/app/page.tsx) đẩy nơi đã có ảnh ở mục chương trình xuống cuối hàng chờ.
- **Vì sao bỏ nút "Full history"?** Người đọc vào trang địa điểm để đọc phần đó, nên không giấu nó sau một lần bấm.
- **Chống dò mật khẩu thế nào?** [LoginThrottle](../backend/src/HeritageTrail.Web/Application/Authentication/LoginThrottle.cs) khóa cặp tài khoản và địa chỉ mạng trong 5 phút sau 10 lần sai. Bộ đếm nằm trong bộ nhớ, nên khởi động lại API sẽ xóa nó.
- **Mỗi thành viên mời được bao nhiêu người?** Tối đa 20 lời mời trong 24 giờ, để hộp thư gửi đi không bị dùng làm công cụ spam.
- **"Other heritage locations" khác gì mục Palaces, Museums?** Theo đề, đó là các nơi có liên kết với tổ chức, nên được giới thiệu thành một mục riêng. Người quản trị đánh dấu bằng ô chọn trong trang sửa địa điểm.
- **Vì sao mục "Before you visit" không ghi năm UNESCO hay kích thước?** Những thứ đó đã có trong phần lịch sử và dòng thời gian. Mục này chỉ giữ lời khuyên để đi thăm, nên không lặp lại.
- **Vì sao không dùng mũi tên và nhãn chữ hoa?** Chúng chỉ để trang trí. Liên kết chữ giờ có gạch chân, tên địa điểm gạch chân khi rê chuột, còn mũi tên chỉ dùng cho nút trước và sau.
- **Tổ chức có thật không?** Không. Đề bài yêu cầu làm web cho một tổ chức, nên tên tổ chức, nhân sự, liên hệ và chương trình là dữ liệu giả định. Địa điểm di sản là thật. [Nguồn tư liệu và ảnh](nguon-tu-lieu.md) ghi phần chữ nào đã được đối chiếu.
- **Quên mật khẩu hoạt động thế nào?** [PasswordService](../backend/src/HeritageTrail.Web/Application/Authentication/PasswordService.cs) gửi một liên kết dùng một lần, hết hạn sau một giờ. Cơ sở dữ liệu chỉ lưu bản băm của mã. Câu trả lời giống nhau dù email có tài khoản hay không, để không ai dò được danh sách thành viên. Đổi mật khẩu xong thì các thiết bị khác bị đăng xuất.
- **Chuyển động trên trang dùng để làm gì?** Ảnh đứng yên bên cạnh và đổi theo đoạn đang đọc, xem [Stage](../frontend/src/components/stage/Stage.tsx). Bấm vào một nơi thì chính ảnh đó mở thành trang tiếp theo, Back thì khép lại đúng chỗ cũ, xem [page-transitions](../frontend/src/components/stage/page-transitions.ts). [Các cột ảnh trong Gallery](../frontend/src/features/gallery/components/GalleryColumns.tsx) chạy ngược chiều như ròng rọc. Màu, cỡ chữ và thời lượng chuyển động lấy từ một chỗ là [tokens.css](../shared/brand/tokens.css). Khi máy bật chế độ giảm chuyển động thì mọi thứ đứng yên.
