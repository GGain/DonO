# DupScan — Thư mục và file do build tạo ra (BUILD-FOLDERS.md)

> Thiết kế phần nhận diện thư mục build, cache của IDE và file do build sinh ra trong module quét trùng (`DonO.DupScan`).
> Tổng quan module và lệnh `dono-cli dupes`: [DUPES.md](DUPES.md). Quy tắc dự án ở cấp cao hơn: [RULES.md §10](../RULES.md) (Project Artifacts) của Dọn Ổ. Kịch bản chạy thử: §10.2.

---

## 1. Vấn đề

Visual Studio, CMake, Flutter, Python… tạo ra rất nhiều file khi build hoặc khi mở dự án:
- cache IntelliSense (`.vs`, `ipch`);
- file trung gian (`obj`, `.obj`, `.pch`);
- kết quả build (`bin\Debug`, `x64\Release`, `build`);
- bản chép tài nguyên dự án vào thư mục kết quả.

Nếu chỉ nhận ra vài tên quen (`node_modules`, `.vs`, `.nuget`, `site-packages`, `.gradle`…), có ba hệ quả:

1. **Con số "bản sao thừa" bị thổi phồng.** Cùng một DLL nằm ở `bin\Debug`, `bin\Release` và ba thư mục `x64\Debug` bị tính là 4 bản thừa. Tuy vậy, chạy *Clean Solution* là cách dọn đúng, không ai đi xoá từng bản.
2. **Danh sách thư mục trùng đầy nhiễu.** Các cặp như `x64\Debug` / `x64\Release`, `samples` / `x64\Release\samples`, và các thư mục con của `.dart_tool\flutter_build` chiếm chỗ của các cặp thật.
3. **Hai bản của cùng một dự án bị coi là "khác nhau".** Mỗi bản tự build nên `.vs` và `.exe` khác nhau, và công cụ báo "mỗi bên có file riêng, cần gộp trước".

Thư mục do build tạo ra thường lớn và tạo lại được bằng cách build lại. Nhưng **không phải mọi thứ trong đó đều tạo lại được**:
- thư mục `bin` của một công cụ học máy có thể chứa mô hình `.weights` đã huấn luyện hàng chục GB;
- thư viện mô hình 3D có nhiều thư mục tên `obj` chứa file `.obj` / `.mtl`;
- bộ dữ liệu huấn luyện thường để ảnh trong `data\obj`.

## 2. Mục tiêu và nguyên tắc

- **Chỉ đọc, chỉ báo cáo.** Việc phân loại chỉ thay đổi cách tính và cách trình bày. Không có gì bị xoá, chuyển hay dọn.
- **Khi nghi ngờ, coi là dữ liệu của người dùng.** Một file chỉ được coi là "tạo lại được" khi có bằng chứng rõ: tên thư mục chỉ công cụ dùng, file dự án ở cùng cấp, file đặc trưng của công cụ, hoặc phần mở rộng của trình biên dịch.
- **Thư mục build không có nghĩa là xoá được.** Thư mục chỉ cho biết *nơi* cần xét. Từng file mới quyết định *cái gì* tạo lại được.
- **Quy tắc đơn giản, giải thích được.** Báo cáo ghi rõ vì sao một thư mục được coi là thư mục build, ví dụ "Nằm cạnh file dự án App.csproj".

## 3. Mô hình dữ liệu

### 3.1 Vùng thư mục (`Zone`, lưu trong `index.bin`)

Thêm hai cờ vào `Zone` (kiểu `byte`, nên không đổi định dạng `index.bin`):

| Cờ | Ý nghĩa | Cách xét file bên trong |
|---|---|---|
| `BuildCache` (16) | Cache của công cụ hoặc IDE: `.vs`, `ipch`, `obj` cạnh dự án… | Mọi file đều tạo lại được |
| `BuildOutput` (32) | Nơi build ghi kết quả: `bin`, `build`, `Release`… cạnh dự án | Xét từng file (mục 5) |

Cờ được kế thừa xuống mọi thư mục con. Các vùng cũ giữ nguyên ý nghĩa: `InstalledApp`, `Dependencies`, `GitInternals`, `RecycleBin`. Đây là các vùng **được quản lý**, tức thuộc về một chương trình. Nếu một nhóm file trùng có bản nằm trong vùng này thì cả nhóm bị tách khỏi con số thừa chính. Hai cờ build **không** thuộc nhóm này, vì file trong thư mục build được xét từng file.

`.vs` trước đây được xếp vào `Dependencies`, nay chuyển sang `BuildCache`.

### 3.2 Nguồn gốc file (`FileOrigin`, tính khi phân tích, không lưu)

| Giá trị | Ý nghĩa |
|---|---|
| `User` | Dữ liệu của người dùng. Gồm cả những gì nằm trong thư mục build mà build không tạo ra |
| `Cache` | Cache hoặc file trung gian của công cụ build hay IDE |
| `BuildProduct` | Chương trình, thư viện, file debug do build tạo từ mã nguồn |
| `BuildCopy` | File trong thư mục kết quả build mà ngoài thư mục build có một bản cùng nội dung |

Ba giá trị sau gọi chung là **tạo lại được**.

## 4. Nhận diện thư mục (`Indexing/BuildFolders.cs`)

Chạy **sau** khi đã liệt kê xong, vì phải biết các file trong một thư mục thì mới thấy được file dự án và file đặc trưng:
- `dupes scan` chạy trước khi lưu `index.bin`;
- `dupes report` chạy sau `ZoneClassifier.Reclassify`.

Mỗi lần chạy, các cờ build cũ bị xoá rồi tính lại từ chính các file trong chỉ mục, nên kết quả luôn khớp với chỉ mục. Chỉ cần một lượt qua toàn bộ file, rồi một lượt qua thư mục theo thứ tự cha trước con (khoảng 4 giây cho 1,2 triệu file, §10.2).

### 4.1 Lớp 1: tên chỉ công cụ dùng (không cần dấu hiệu gì thêm), cho cờ `BuildCache`

`.vs`, `ipch`, `__pycache__`, `CMakeFiles`, `.pytest_cache`, `.mypy_cache`, `.ruff_cache`, `.dart_tool`, `.angular`, `.next`, `.nuxt`, `.parcel-cache`, `.turbo`, `.sass-cache`, `.cxx`, `.externalNativeBuild`, `_ReSharper.Caches`.

### 4.2 Lớp 2: tên mơ hồ, chỉ tính khi có file dự án ở cùng cấp

Thư mục cha của nó phải chứa file dự án. Cách làm này giống RULES.md §10: "`bin` đứng một mình không bao giờ bị xoá".

| Tên | Cờ |
|---|---|
| `obj`, `Intermediate`, `DerivedDataCache` | `BuildCache` |
| `bin`, `build`, `out`, `dist`, `target`, `Debug`, `Release`, `RelWithDebInfo`, `MinSizeRel`, `x64`, `x86`, `Win32`, `ARM64`, `Objects`, `Listings` | `BuildOutput` |
| `packages` cạnh `.sln` hoặc `.slnx` (thư mục NuGet tải gói về) | `Dependencies` |

**File dự án:**
- Theo phần mở rộng: `.sln`, `.slnx`, `.csproj`, `.vbproj`, `.fsproj`, `.vcxproj`, `.vcproj`, `.dsp`, `.dsw`, `.pro` (Qt), `.uvprojx` / `.uvproj` (Keil), `.ewp` (IAR), `.cbp` (Code::Blocks), `.uproject` (Unreal).
- Theo tên file: `CMakeLists.txt`, `Makefile`, `GNUmakefile`, `meson.build`, `SConstruct`, `package.json`, `pubspec.yaml`, `pom.xml`, `build.gradle(.kts)`, `settings.gradle(.kts)`, `build.xml`, `setup.py`, `pyproject.toml`, `Cargo.toml`, `go.mod`, `composer.json`, `Directory.Build.props`.

`packages` chỉ tính khi nằm cạnh file solution, vì monorepo Flutter hoặc Node để **mã nguồn** trong `packages` (ví dụ `packages\api_client` cạnh `pubspec.yaml`).

### 4.3 Lớp 3: file đặc trưng bên trong, đặt tên thư mục là gì cũng được

| Dấu hiệu | Cờ | Ghi chú |
|---|---|---|
| Có `CMakeCache.txt`, `build.ninja` hoặc `CACHEDIR.TAG` | `BuildOutput` | Thư mục build của CMake, Ninja/Meson, Rust |
| Có thư mục con `X.tlog` chứa `X.lastbuildstate` | `BuildOutput` | Thư mục trung gian của mọi dự án C++ trong Visual Studio. Không áp dụng khi thư mục đó chứa file dự án (dự án build ngay vào thư mục mã nguồn) |
| Có `pyvenv.cfg` | `Dependencies` | Môi trường ảo Python |

## 5. Phân loại từng file (`Analysis/GeneratedFiles.cs`)

Chạy sau khi đã có các nhóm file trùng (`DuplicateFinder`), theo thứ tự:

1. Trong vùng `BuildCache`: `Cache`.
2. Trong vùng `BuildOutput`, xét phần mở rộng:
   - **Trung gian, cho `Cache`:** `.obj`, `.o`, `.pch`, `.ipch`, `.idb`, `.ilk`, `.iobj`, `.ipdb`, `.tlog`, `.lastbuildstate`, `.unsuccessfulbuild`, `.sbr`, `.bsc`, `.res`, `.exp`, `.pyc`, `.pyo`, `.class`, `.dill`, `.cache`, `.crf`, `.dep`, `.d`.
   - **Sản phẩm, cho `BuildProduct`:** `.exe`, `.dll`, `.lib`, `.a`, `.so`, `.dylib`, `.pyd`, `.pdb`, `.winmd`, `.pri`, `.xbf`, `.jar`, `.war`, `.aar`, `.apk`, `.aab`, `.appx`, `.msix`, `.nupkg`, `.snupkg`, `.vsix`, `.wasm`, `.elf`, `.axf`, `.hex`, `.ocx`.
   - Còn lại: `User`.
3. Nằm cạnh file dự án Visual Studio (`.sln`, `.slnx`, `.vcxproj`, `.vcproj`, `.dsw`, `.dsp`), ngoài thư mục build: các file đuôi `.sdf`, `.opensdf`, `.VC.db`, `.VC.opendb`, `.ncb`, `.aps`, `.suo` (cache IntelliSense, designer, tuỳ chọn cá nhân) và `.obj`, `.pch`, `.idb`, `.ilk`, `.sbr`, `.bsc` (dự án build ngay vào thư mục mã nguồn) cho `Cache`. Cùng đuôi `.sdf` nhưng ở chỗ khác thì là dữ liệu, vì đó cũng là định dạng cơ sở dữ liệu SQL Server Compact.
4. **Bản chép khi build.** File `User` trong vùng `BuildOutput` thành `BuildCopy` khi nhóm trùng của nó có ít nhất một bản **ngoài** mọi thư mục build. Ví dụ: `GUI\content\intro.mov` và `x64\Release\content\intro.mov`.
   - File chỉ có trong các thư mục build vẫn là `User`. Ví dụ: hai bản mô hình `.weights` ở hai ổ khác nhau, đều nằm trong `bin`, là dữ liệu bị trùng thật.
   - Nhóm khớp theo tên và kích thước (file nhỏ dưới `--min-size`) cũng được dùng ở bước này. Sai thì cũng chỉ lệch vài KB trong báo cáo.

**Lưu ý về sản phẩm build:**
- `.exe`, `.dll`, `.pdb` build lại từ mã nguồn thì có, nhưng **bản đã giao cho khách không build lại ra giống hệt**. Muốn phân tích lỗi của bản đó thì phải giữ `.pdb` của nó.
- DLL của bên thứ ba chép vào `bin` chỉ có lại khi còn nguồn gốc của nó (SDK, NuGet, thư mục `external`).

Báo cáo ghi rõ cả hai điều này.

## 6. Tác động lên phân tích và báo cáo

| Chỗ | Trước | Sau |
|---|---|---|
| Con số thừa chính (`WastedBytes`) | `kích thước × (số bản − 1)` cho nhóm không có bản nào trong vùng được quản lý | Chỉ tính các bản `User`: `kích thước × (số bản User − 1)`. Nhóm có dưới 2 bản `User` không vào danh sách "File trùng" |
| `GeneratedWastedBytes` (mới) | | Phần còn lại của các nhóm đó, tức bản thừa do build tạo |
| `RegenerableBytes` (mới) | | Tổng mọi file tạo lại được ngoài vùng được quản lý, trùng hay không |
| Suy ra cặp thư mục (bỏ phiếu) | Mọi bản đều được dùng | Chỉ dùng các bản `User`. Giới hạn 12 bản cũng tính trên số bản `User` |
| Đo cặp thư mục (`Measure`) | Mọi file đều tính | File tạo lại được nằm ở `GeneratedFiles` / `GeneratedBytes`, không bao giờ bị tính là "chỉ có ở đây". Bản chép trong thư mục build **không** được coi là bản sao lưu của bên kia, vì Clean là mất |
| Git | Bỏ qua kho trong `Dependencies` | Bỏ qua thêm kho trong thư mục build, ví dụ `build\_deps\*-src` của CMake FetchContent |
| File nén đã giải nén | | Bỏ qua file nén tạo lại được |
| Danh sách file trùng (.csv) | 5 cột | Thêm cột cuối **Nguồn gốc**: Dữ liệu / Cache của công cụ / Sản phẩm build / Bản chép khi build. Cột thêm ở cuối nên script đọc 5 cột đầu vẫn chạy |
| Báo cáo HTML | | Tab **Thư mục build**: mỗi thư mục build cấp cao nhất ngoài vùng được quản lý, kèm loại, lý do nhận diện, dung lượng theo nguồn gốc, phần dữ liệu riêng và 5 file dữ liệu lớn nhất. Có bộ lọc "Chỉ thư mục có dữ liệu riêng". Trang tổng quan có thêm ô "tạo lại được"; tab File trùng gắn nhãn cho bản do build tạo |

Cách dọn được gợi ý là **Clean Solution hoặc xoá cả thư mục cache**, không phải xoá từng bản trùng. Thư mục có dữ liệu riêng phải chuyển các file đó ra trước.

## 7. Các quyết định đã cân nhắc

**File dự án chỉ xét ở cùng cấp, không xét lên cấp ông.**
- Xét thêm cấp ông thì bắt thêm được một số thư mục kết quả thật, ví dụ `objL\x64` hay `[out]\x64` của thư viện C++ tự build.
- Nhưng cũng bắt nhầm thư viện bên thứ ba: DLL gốc đi kèm gói NuGet (`SqlServerTypes\x86`), thư mục `bin` của một SDK.
- Phần lớn trường hợp thật đã được dấu hiệu `.lastbuildstate` (mục 4.3) bắt chắc chắn hơn.

**`obj` phải có file dự án đi kèm.** Có nhiều thư mục `obj` không phải của công cụ build:
- mô hình 3D (`.obj` + `.mtl`) trong thư viện 3ds Max;
- ảnh huấn luyện của darknet/YOLO (`data\obj`);
- thậm chí bản sao lưu mô hình trong `bin\x64\Debug\obj\Backup\*.weights`.

**Thư mục chứa file dự án không bao giờ là thư mục build.**
- Có dự án C++ build ngay vào thư mục mã nguồn (ví dụ bản mẫu của một thư viện giao diện MFC), nên trong thư mục mã nguồn có cả `.lastbuildstate`. Coi cả thư mục là "kết quả build" thì sai.
- Các file `.obj` / `.pch` ở đó được xử lý theo từng file (mục 5, bước 3).

**Quy tắc "trùng từ 50% thì báo ở cấp cao hơn" vẫn tính cả file build.**
- Cách khác là chỉ tính dữ liệu `User`. Một dự án mà phần lớn dung lượng là file build thì khi đó chỉ còn phần dữ liệu thật, nhỏ hơn nhiều.
- Cách đó giúp hai bản của một dự án hiện thành một cặp. Nhưng nó cũng gộp nhóm `packages` giống hệt vào một cặp dự án "trùng một phần", khó xử lý hơn.
- Đây là thay đổi có lợi có hại và nằm ngoài việc nhận diện build, nên giữ nguyên quy tắc cũ (`FolderAnalyzer.DrillDown`).

**`.vs` chuyển từ `Dependencies` sang `BuildCache`.** Nhờ vậy nó hiện trong tab Thư mục build. Thư mục `.vs` không bị ẩn mất nữa, và cặp thư mục chứa nó không bị bộ lọc "Ẩn phần mềm, thư viện, .git" che đi.

## 8. Giới hạn còn lại

- **Thư mục kết quả đặt tên tuỳ ý, nằm xa file dự án và không có file trung gian** (ví dụ `<dự án>\<tên công ty>\x64\Debug`, `Testing\v0.02`). Các thư mục này vẫn là dữ liệu, nên còn vài cặp nhiễu kiểu `x64\Debug` / `x64\Release`.
- **File đuôi lạ, chỉ trùng giữa các thư mục build.** Ví dụ: tài nguyên Flutter trong `build\app\intermediates`, hay `kernel_blob.bin`. Các file này vẫn là `User`, nên có thể tạo nhóm như `mergeDebugAssets` / `flutter\debug`.
- **SDK tải về nằm trong thư mục build** được tính là dữ liệu (ví dụ file `.zip` của Firebase C++ SDK mà CMake tải vào `build`).
- **SDK có file dự án ở gốc** bị coi là thư mục build (ví dụ `.tools\flutter\bin`). Các `.exe` / `.dll` trong đó tính là sản phẩm build, dù thực ra công cụ tải chúng về.
- **DLL bên thứ ba có sẵn trong repo** và nằm trong `build` (ví dụ của darknet) bị tính là sản phẩm build.
- **Chưa nhận ra** Unity (`Library`, `Temp` cạnh `ProjectSettings`) và Xcode (`DerivedData`): chưa có dự án mẫu để kiểm.
- **Lệnh `compare` chưa bỏ qua file build.**
- **Danh sách tên và dấu hiệu nên dùng chung** với `projectArtifact` của RULES.md §10.

## 9. Mã nguồn

| File | Vai trò |
|---|---|
| `Indexing/FileIndex.cs` | Cờ `Zone.BuildCache`, `Zone.BuildOutput` |
| `Indexing/BuildFolders.cs` | Nhận diện thư mục (mục 4), lý do hiển thị (`Explain`) |
| `Analysis/GeneratedFiles.cs` | `FileOrigin` và phân loại từng file (mục 5) |
| `Analysis/FolderAnalyzer.cs` | Bỏ phiếu và đo cặp thư mục không tính file tạo lại được |
| `Reporting/ReportBuilder.cs`, `ReportModel.cs`, `report.html` | Con số thừa, tab Thư mục build, nhãn nguồn gốc |
| `Reporting/ReportWriter.cs` | Cột Nguồn gốc trong danh sách file trùng (.csv) |
| `Git/GitAnalyzer.cs` | Bỏ qua kho trong thư mục build |
| `DupScanner.cs` | Gọi `BuildFolders.Mark` sau khi liệt kê (`Scan`) và sau `Reclassify` (`Report`); tính `FileOrigin` sau khi tìm file trùng |

## 10. Kiểm thử

### 10.1 Test tự động (`tests/DonO.DupScan.Tests/BuildFolderTests.cs`)

**Quy tắc thư mục.** Chạy trên chỉ mục dựng trong bộ nhớ, không ghi gì xuống đĩa:
- `bin` cạnh `.csproj` là build;
- `bin`, `x64`, `obj` không có file dự án (ảnh, bộ cài, mô hình 3D) là dữ liệu;
- `obj` cạnh dự án là cache;
- các tên chỉ công cụ dùng là cache;
- `build` của Flutter;
- `Release` có file solution ở cấp ông vẫn là dữ liệu;
- thư mục có `CMakeCache.txt`;
- thư mục có `X.tlog\X.lastbuildstate`;
- dự án build ngay vào thư mục mã nguồn;
- `.venv`;
- `packages` cạnh `.sln` so với cạnh `pubspec.yaml`;
- đánh dấu lại sau khi file dự án biến mất.

**Nguồn gốc file:**
- sản phẩm, trung gian và dữ liệu trong `bin`;
- mọi file trong `.vs`;
- `.sdf` cạnh solution so với `.sdf` dữ liệu;
- bản chép khi build so với `.weights` chỉ có trong `bin`.

**Tích hợp, dùng file thật trong thư mục tạm:**
- con số thừa chỉ tính bản dữ liệu;
- tab thư mục build có lý do, dung lượng và file dữ liệu lớn nhất;
- hai bản dự án tự build riêng vẫn là "giống hệt";
- `bin\Debug` và `bin\Release` không thành cặp thư mục;
- bỏ qua kho git do CMake tải vào `build\_deps`.

### 10.2 Kịch bản chạy thử

Cấu hình: Windows 10 hoặc 11, một hay nhiều ổ có các loại dự án sau (dự án mã nguồn mở bất kỳ, đã build):
- ứng dụng Flutter đã build;
- solution C++ lớn đã mở bằng Visual Studio (có `.vs`), trong đó có dự án build ngay vào thư mục mã nguồn;
- dự án dùng CMake có `build\_deps`;
- dự án .NET có NuGet `packages` cạnh `.sln`;
- công cụ học máy có mô hình `.weights` trong `bin`, chép thành hai bản ở hai ổ;
- thư mục `Release` chứa ảnh, và thư mục `x64` của một bộ cài phần mềm;
- một thư viện (ví dụ OpenCV) vừa nằm trong `external\…` vừa được chép vào `x64\Debug` của từng dự án.

Chạy `dono-cli dupes scan` trên các ổ đó, rồi `dono-cli dupes report` (dùng lại chỉ mục và mã băm đã lưu, không quét lại).

| Trường hợp | Mong đợi |
|---|---|
| Thư mục `build` của ứng dụng Flutter | Nhận ra là thư mục build nhờ `pubspec.yaml` |
| `.vs` của solution C++ | Nhận ra là cache, hiện trong tab Thư mục build |
| Dự án build ngay vào thư mục mã nguồn | Thư mục mã nguồn không bị coi là thư mục build; `.obj`, `.pch` ở đó được xét theo từng file |
| Kho git trong `build\_deps` | Bỏ qua |
| `bin` của công cụ học máy | Là thư mục build, nhưng `.weights` vẫn là dữ liệu và vẫn tính vào con số thừa |
| `Release` chứa ảnh, `x64` của bộ cài | Vẫn là dữ liệu |
| Thư viện chép vào nhiều dự án | Bản trong `external\…` vẫn tính là trùng; bản trong `x64\Debug` của từng dự án thì không |
| Thư mục build chỉ nhận ra nhờ cấp ông (§7) hay nhờ `.lastbuildstate` | Có trong tab Thư mục build, kèm lý do |
| Các con số ở Tổng quan | Tổng ba con số thừa (bản sao thừa; thừa trong phần mềm, thư viện, `.git`; thừa do build) bằng tổng phần thừa của mọi nhóm trùng. Tab Thư mục build chia dung lượng thành cache, sản phẩm build, bản chép khi build và dữ liệu riêng, cộng lại bằng tổng |
