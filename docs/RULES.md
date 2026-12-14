# Dọn Ổ — ĐẶC TẢ & HƯỚNG DẪN VIẾT RULE (RULES.md)

> Dành cho người viết và người duyệt rule. Yêu cầu chung xem [REQUIREMENTS.md](REQUIREMENTS.md); kiến trúc và an toàn xem [DESIGN.md](DESIGN.md).
>
> Nguyên tắc thiết kế:
> - Rule là **dữ liệu**, không phải mã. Rule mô tả *ở đâu* và *là gì*. Việc *xử lý thế nào* do engine quyết định theo rủi ro hiệu lực (DESIGN, Phần B).
> - Thêm một app phổ biến chỉ cần 5–10 dòng nhờ **template**.
> - Mọi thứ có thể chạy lệnh (handler) đều **biên dịch sẵn trong engine**. Rule chỉ gọi handler theo ID và truyền tham số đã được kiểm tra kiểu.
>
> **Giấy phép:** mọi thứ trong `rules/` được phát hành theo **CC0 1.0** ([rules/LICENSE](../rules/LICENSE)), khác với code (GPL-3.0-or-later). Gửi PR rule nghĩa là đồng ý hiến tặng phần đó vào miền công cộng. Không chép rule từ công cụ khác có giấy phép hạn chế hơn.
>
> ⚠️ Các đường dẫn ứng dụng trong ví dụ chỉ để **minh họa schema**. Mỗi rule thật phải được khảo sát trên máy thật và ghi `testedVersions` / `lastVerified`.

---

## 1. Cấu trúc kho rule

Kho rule nằm trong thư mục `rules/` của chính repo này. Khi phát hành, `manifest.json`, `manifest.json.sig` và các pack được đăng kèm GitHub Release; app đồng bộ từ đó.

```text
rules/
├── manifest.json            # Mục lục, version, hash từng file, danh sách thu hồi
├── manifest.json.sig        # Chữ ký Ed25519 (detached) trên đúng các byte của manifest.json
├── templates/
│   ├── chromium.json        # Cache Chromium/Electron/CEF
│   ├── jetbrains.json
│   └── versioned.json       # Thư mục theo phiên bản, giữ N bản mới nhất
├── packs/
│   ├── 01_architecture_3d.json
│   ├── 02_video_graphic.json
│   ├── 03_software_dev.json
│   ├── 04_ott_social.json
│   ├── 05_office_accounting.json
│   ├── 06_gaming_emulators.json
│   ├── 07_browsers.json
│   ├── 08_windows_system.json   # Tách khỏi browsers vì cần admin và handler riêng
│   └── 09_project_artifacts.json
└── fixtures/<itemId>/       # Cây thư mục mẫu + kết quả mong đợi, dùng cho CI
```

Rule cục bộ của người dùng đặt trong `%LOCALAPPDATA%\DonO\rules.local\*.json`. Cùng schema, nhưng `itemId` bắt buộc có tiền tố `local.`. Rule cục bộ chịu sàn rủi ro Warning và không dùng được cho mục cấp máy (DESIGN §B4.7).

---

## 2. Manifest & chữ ký

```json
{
  "schemaVersion": 2,
  "rulesetVersion": 2026120501,
  "channel": "stable",
  "minEngineVersion": "1.0.0",
  "publishedAt": "2026-12-05T08:00:00Z",
  "templates": [
    { "path": "templates/chromium.json", "sha256": "…", "size": 2210 }
  ],
  "packs": [
    { "packId": "03_software_dev", "path": "packs/03_software_dev.json", "sha256": "…", "size": 18342 }
  ],
  "revokedItems": [
    { "itemId": "capcut.cache", "reason": "CapCut bản mới đổi cấu trúc thư mục, đang khảo sát lại" }
  ]
}
```

**Quy trình đồng bộ**

1. Tải `manifest.json` và `manifest.json.sig`. Xác minh chữ ký bằng khóa công khai nhúng trong exe. Nhúng **2 khóa** để có thể xoay khóa.
2. **Chống hạ cấp**: chỉ chấp nhận khi `rulesetVersion` lớn hơn bản đang dùng.
3. Nếu `minEngineVersion` lớn hơn version engine hiện tại thì giữ bộ rule cũ và nhắc người dùng cập nhật app.
4. Chỉ tải những file có `sha256` thay đổi, rồi kiểm tra hash.
5. Validate schema và lint an toàn cho toàn bộ bộ rule mới.
6. Ghi vào `rules\staging\`, sau đó hoán đổi nguyên tử: `current` thành `previous`, `staging` thành `current`.
7. Bất kỳ bước nào lỗi thì giữ nguyên `current`. Ghi log, không làm phiền người dùng.

Khóa bí mật để ký được giữ **offline**, không đặt trong CI. Có thể ký bằng một lệnh CLI chạy trên máy của người phát hành.

---

## 3. Pack → App → Item

```json
{
  "schemaVersion": 2,
  "packId": "03_software_dev",
  "name": { "vi": "Lập trình", "en": "Software development" },
  "apps": [
    {
      "appId": "vscode",
      "appName": "Visual Studio Code",
      "detect": { "anyOf": [ { "pathExists": "%APPDATA%/Code" } ] },
      "processes": ["Code"],
      "services": [],
      "protect": ["%APPDATA%/Code/User"],
      "items": [ /* xem §11 */ ],
      "meta": {
        "references": ["https://…"],
        "testedVersions": ["<điền khi khảo sát>"],
        "lastVerified": "2026-12-01",
        "maintainers": ["<github-handle>"]
      }
    }
  ]
}
```

### 3.1 Trường của App

| Trường | Bắt buộc | Ý nghĩa |
|---|---|---|
| `appId` | ✔ | ID ổn định, viết thường, không đổi sau khi phát hành |
| `appName` | ✔ | Tên hiển thị |
| `detect` | | Điều kiện để coi là app *đã cài*: `anyOf`/`allOf` gồm `pathExists`, `uninstallEntry` (regex DisplayName), `appxPackage`, `registryKey`. Không khai báo thì coi là có nếu ít nhất một target tồn tại. |
| `processes` | | Tên tiến trình, không có `.exe` |
| `services` | | Tên dịch vụ Windows |
| `protect` | | Đường dẫn được thêm vào vùng cấm toàn cục (DESIGN §B4.6) |
| `items` | ✔ | Danh sách mục dọn |
| `meta` | ✔ | `references`, `testedVersions`, `lastVerified`, `maintainers` |

### 3.2 Trường của Item

| Trường | Bắt buộc | Ý nghĩa |
|---|---|---|
| `itemId` | ✔ | `<appId>.<tên>`, ổn định. Lịch sử, khu cách ly và danh sách thu hồi đều tham chiếu ID này. |
| `name`, `explain`, `impact` | ✔ | Văn bản đa ngôn ngữ `{ "vi": "…", "en": "…" }`, bắt buộc có `vi`. `explain` trả lời *"Đây là gì?"*; `impact` trả lời *"Xóa thì sao?"*. |
| `kind` | ✔ | Loại dữ liệu (§6), quyết định sàn rủi ro |
| `risk` | ✔ | `Safe` / `Warning` / `Critical`. Không được thấp hơn sàn của `kind`. |
| `targets` | ✔* | Danh sách target (§4). *Không bắt buộc nếu dùng `use` (template) hoặc `projectArtifact`. |
| `scope` | | `contents` (mặc định: xóa nội dung, giữ thư mục gốc) / `folder` (xóa cả thư mục target) |
| `filters` | | §6 |
| `grouping` | | §7 |
| `action` | | `delete` (mặc định) / `handler` / `guide` (§8) |
| `appRunning` | | `block` / `skipLocked`. Mặc định suy ra theo rủi ro (DESIGN §B7). |
| `clearReadOnly` | | Cho phép xóa file read-only. Mặc định `false`. |
| `relocate` | | `{ "allowed": true, "method": "junction" \| "appSetting", "guide": {…}, "testedVersions": [...] }` |
| `typicalMaxGB` | | Ngưỡng để phát hiện bất thường về dung lượng |
| `use`, `with` | | Dùng template (§9) |
| `projectArtifact` | | Chế độ quét dự án (§10) |

---

## 4. Target & Resolver

### 4.1 Dạng rút gọn (chuỗi)

Một chuỗi được hiểu là resolver `env`/`knownFolder`. Trong rule **dùng `/`** để khỏi phải escape `\\` trong JSON; engine tự chuyển thành `\`.

```json
"targets": [
  "%LOCALAPPDATA%/npm-cache/_cacache",
  "{Documents}/3ds Max 20??/autoback"
]
```

- **Biến môi trường** (danh sách trắng): `%LOCALAPPDATA%`, `%APPDATA%`, `%USERPROFILE%`, `%TEMP%`, `%PROGRAMDATA%`, `%WINDIR%`, `%SYSTEMDRIVE%`. Biến khác bị lint từ chối.
- **Known Folder** (đọc qua `SHGetKnownFolderPath`, nên đúng cả khi thư mục đã chuyển sang D: hoặc OneDrive): `{Documents}`, `{Desktop}`, `{Downloads}`, `{Pictures}`, `{Videos}`, `{Music}`, `{SavedGames}`.

### 4.2 Dạng đầy đủ (object)

| `from` | Ví dụ | Ghi chú |
|---|---|---|
| `registry` | `{ "from": "registry", "key": "HKCU\\Software\\Valve\\Steam", "value": "SteamPath", "subPath": "steamapps/shadercache" }` | `key` giữ `\\` vì tên key Registry được phép chứa `/`. Đọc cả nhánh 64-bit và 32-bit nếu khai báo `"view": "both"`. |
| `jsonFile` | `{ "from": "jsonFile", "file": "%APPDATA%/Foo/settings.json", "jsonPath": "$.cache.dir", "subPath": "" }` | Chỉ hỗ trợ tập con JSONPath đơn giản (`$.a.b`, `$.a['b c']`) |
| `iniFile` | `{ "from": "iniFile", "file": "…", "section": "Paths", "key": "Temp" }` | |
| `appx` | `{ "from": "appx", "packageFamily": "MSTeams_8wekyb3d8bbwe", "subPath": "LocalCache/Microsoft/MSTeams" }` | Phân giải thành `%LOCALAPPDATA%\Packages\<PackageFamily>\…`. Cho phép `*` trong `packageFamily`. |
| `projectRoots` | `{ "from": "projectRoots" }` | Các thư mục dự án người dùng đã chọn. Chỉ dùng được với `projectArtifact`. |

**Quy tắc chung**

- Mọi target qua PathGuard (DESIGN §B4).
- Target từ `registry`/`jsonFile`/`iniFile` chịu sàn rủi ro **Warning**, vì giá trị nằm ngoài tầm kiểm soát của người viết rule.
- Giá trị rỗng, tương đối hoặc không tồn tại thì bỏ qua target đó (không phải lỗi). Hiện trong `rules test` là "không tìm thấy".
- Nhiều target cùng trỏ về một chỗ thì **khử trùng lặp theo đường dẫn cuối cùng** (ví dụ đường dẫn mặc định và đường dẫn trong Registry giống nhau), để không đếm hai lần.
- Wildcard: chỉ `*` và `?` trong phạm vi một thành phần, không đặt ở thành phần đầu sau gốc (DESIGN §B4.5).

---

## 5. Kind & sàn rủi ro

| `kind` | Ý nghĩa | Sàn rủi ro |
|---|---|---|
| `cache` | Dữ liệu đệm tự tạo lại | Safe |
| `temp` | File tạm | Safe |
| `log` | Log | Safe |
| `crashDump` | Dump/báo cáo lỗi | Safe |
| `shaderCache` | Cache shader GPU | Safe |
| `updateCache` | Bộ cài/bản cập nhật đã tải | Safe |
| `packageCache` | Gói tải lại được từ mạng (npm, NuGet, Maven…) | Safe |
| `buildArtifact` | `node_modules`, `bin/obj`, `target`… | Warning |
| `oldVersion` | Thư mục của phiên bản app cũ | Warning |
| `backup` | Autoback, bản sao lưu | Warning |
| `leftover` | Dữ liệu của app đã gỡ | Warning |
| `offlineData` | Dữ liệu offline/đồng bộ (Office cache, `.ost`, Service Worker) | Critical |
| `vmDisk` | Ổ đĩa ảo: `.vhdx`, AVD, máy ảo giả lập | Critical |
| `userData` | Lịch sử chat, file nhận, dự án, cài đặt | Critical |

---

## 6. Filters

```json
"filters": {
  "include": ["*.tmp", "*.log"],
  "exclude": ["*.lock"],
  "excludePaths": ["index/*"],
  "minAgeDays": 7,
  "ageBasis": "lastWrite",
  "keepNewest": 3,
  "minFileSizeKB": 0,
  "expectedExtensions": [".max", ".bak"]
}
```

| Trường | Ý nghĩa |
|---|---|
| `include` / `exclude` | Glob trên **tên** file. Mặc định là tất cả. |
| `excludePaths` | Glob trên đường dẫn **tương đối** so với target |
| `minAgeDays` | Chỉ chọn file cũ hơn N ngày. Thư mục rỗng sau khi lọc được dọn từ dưới lên. |
| `ageBasis` | `lastWrite` (mặc định) / `creation`. **Không** hỗ trợ `lastAccess`: Windows thường không cập nhật trường này. |
| `keepNewest` | Luôn giữ N mục mới nhất ở cấp con trực tiếp của target, bất kể tuổi. Dùng cho backup, autoback, thư mục phiên bản. |
| `expectedExtensions` | Có file đuôi "dữ liệu người dùng" không nằm trong danh sách này thì coi là bất thường (DESIGN §B13) |

Kết quả quét luôn trả về **hai con số**: tổng dung lượng của mục, và dung lượng *đủ điều kiện* xóa sau khi áp filter.

---

## 7. Grouping: đa tài khoản / đa profile

```json
"grouping": {
  "by": "subfolder",
  "label": { "from": "jsonFile", "file": "{target}/../Local State", "jsonPath": "$.profile.info_cache['{name}'].name" },
  "markActive": "openHandles",
  "selection": "manual"
}
```

- `by: "subfolder"`: mỗi thư mục con của target thành một dòng riêng. `by: "match"`: mỗi kết quả khớp wildcard trong target (ví dụ từng profile `User Data/*`) thành một dòng riêng.
- Mỗi dòng gồm: nhãn, dung lượng, **mtime mới nhất trong cây con**, và trạng thái "Đang dùng".
- `label`: lấy tên thân thiện (tên profile Chrome…). Trong biểu thức, `{name}` là tên thư mục con và `{target}` là đường dẫn target.
- `markActive: "openHandles"`: thư mục con có file đang bị mở (theo Restart Manager) thì bị khóa, không cho chọn.
- `selection: "manual"`: không bao giờ tick sẵn. Bắt buộc dùng giá trị này với `kind: userData`.

---

## 8. Action

```json
"action": { "type": "delete" }

"action": { "type": "handler", "id": "docker.builderPrune", "params": { "olderThanHours": 168 } }

"action": { "type": "guide",
            "steps": { "vi": ["Mở Telegram → Cài đặt → Nâng cao → Quản lý bộ nhớ thiết bị", "Bấm \"Xóa tất cả\""] } }
```

- **`delete`**: engine chọn cách xử lý (xóa vĩnh viễn hoặc cách ly) theo rủi ro hiệu lực.
- **`handler`**: gọi một handler biên dịch sẵn (§12). Rule chỉ truyền `params`, và params được kiểm tra theo schema riêng của từng handler.
- **`guide`**: chỉ hiển thị hướng dẫn. Không rủi ro, và là cách nhanh nhất để "hỗ trợ" một app khó xử lý.
- Một item có thể vừa có `targets` (để **đo** dung lượng) vừa có `action` là `handler` hoặc `guide` (để **dọn**).

---

## 9. Template

Template là dữ liệu nằm trong `templates/`, được mở rộng thành item lúc nạp. Tham số được thay thế dạng `{param}`.

```json
{
  "templateId": "chromium.profileCache",
  "params": ["base"],
  "kind": "cache",
  "risk": "Safe",
  "targets": [
    "{base}/Cache",
    "{base}/Code Cache",
    "{base}/GPUCache",
    "{base}/DawnCache",
    "{base}/DawnGraphiteCache",
    "{base}/DawnWebGPUCache"
  ],
  "scope": "folder",
  "appRunning": "block",
  "protect": [
    "{base}/Local Storage", "{base}/IndexedDB", "{base}/Session Storage",
    "{base}/Cookies", "{base}/Network", "{base}/Login Data", "{base}/Web Data",
    "{base}/History", "{base}/Bookmarks", "{base}/Preferences", "{base}/Secure Preferences"
  ]
}
```

Áp dụng vào app:

```json
{ "itemId": "chrome.cache", "use": "chromium.profileCache",
  "with": { "base": "%LOCALAPPDATA%/Google/Chrome/User Data/*" },
  "grouping": { "by": "match", "label": { "from": "jsonFile", "file": "%LOCALAPPDATA%/Google/Chrome/User Data/Local State", "jsonPath": "$.profile.info_cache['{name}'].name" } } }
```

Template đề xuất cho giai đoạn 2:

| Template | Dùng cho |
|---|---|
| `chromium.profileCache` | Chrome, Edge, Cốc Cốc, Brave, Opera (theo từng profile) |
| `electron.appCache` | Ứng dụng Electron/CEF: VS Code, Discord, Slack, Notion, Zalo PC (cần khảo sát)… Cùng bộ thư mục với Chromium nhưng nằm ngay trong thư mục app. |
| `jetbrains.ide` | `caches`, `log`, và thư mục phiên bản cũ của IntelliJ, Rider, PyCharm, Android Studio… |
| `versioned.keepLatest` | Thư mục có tên chứa số phiên bản (Gradle wrapper, IDE, 3ds Max 20xx…), giữ N bản mới nhất theo **số phiên bản**, không theo ngày |

Item dùng template có thể ghi đè `name`/`explain`/`impact`/`risk`. Riêng `risk` chỉ được **tăng**, không được giảm.

---

## 10. Quét dự án (Project Artifacts)

```json
{
  "itemId": "dev.node_modules",
  "name": { "vi": "Thư viện Node.js của dự án (node_modules)" },
  "kind": "buildArtifact",
  "risk": "Warning",
  "projectArtifact": {
    "markers": ["package.json"],
    "dirs": ["node_modules"],
    "staleAfterDays": 60
  },
  "explain": { "vi": "Thư viện tải về khi chạy npm/yarn/pnpm install." },
  "impact": { "vi": "Phải chạy lại lệnh install trước khi build. Mã nguồn không bị ảnh hưởng." }
}
```

| Hệ sinh thái | `markers` (cùng cấp với thư mục artifact) | `dirs` | Dấu hiệu bên trong (tùy chọn) |
|---|---|---|---|
| Node.js | `package.json` | `node_modules` | |
| .NET | `*.csproj`, `*.fsproj`, `*.vbproj` | `bin`, `obj` | `obj/project.assets.json` |
| Rust | `Cargo.toml` | `target` | `target/CACHEDIR.TAG` |
| Maven | `pom.xml` | `target` | |
| Gradle / Android | `build.gradle`, `build.gradle.kts` | `build`, `.gradle` | |
| Flutter / Dart | `pubspec.yaml` | `build`, `.dart_tool` | |
| Python | (không cần) | `.venv`, `venv`, `__pycache__` | `.venv/pyvenv.cfg` |

**Quy tắc an toàn riêng**

- Người dùng phải tự chọn thư mục gốc để quét. Dọn Ổ không tự quét toàn ổ.
- Thư mục chỉ được coi là artifact khi có **marker ở cùng cấp**. Đây là lý do `bin` đứng một mình không bao giờ bị xóa.
- Không đi vào bên trong artifact khi tìm kiếm (vừa nhanh hơn, vừa tránh `node_modules` lồng nhau). Bỏ qua `.git`.
- Dự án có file `.donokeep` ở thư mục gốc thì bỏ qua hoàn toàn.
- Hiển thị theo **dự án**, kèm "lần sửa cuối" (mtime của `.git/index` nếu có, nếu không thì của các marker). Dự án quá `staleAfterDays` được gợi ý trước.

---

## 11. Ví dụ đầy đủ (minh họa)

### 11.1 VS Code: template + mục riêng

```json
{
  "appId": "vscode",
  "appName": "Visual Studio Code",
  "detect": { "anyOf": [ { "pathExists": "%APPDATA%/Code" } ] },
  "processes": ["Code"],
  "protect": ["%APPDATA%/Code/User"],
  "items": [
    {
      "itemId": "vscode.cache",
      "use": "electron.appCache",
      "with": { "base": "%APPDATA%/Code" },
      "name": { "vi": "Cache giao diện, GPU và mã JS" },
      "explain": { "vi": "Dữ liệu đệm do Electron tạo ra khi chạy VS Code." },
      "impact": { "vi": "Không mất cài đặt hay extension. Lần mở đầu tiên sau khi dọn có thể chậm hơn vài giây." }
    },
    {
      "itemId": "vscode.logs",
      "targets": ["%APPDATA%/Code/logs"],
      "kind": "log", "risk": "Safe",
      "filters": { "minAgeDays": 3 },
      "appRunning": "skipLocked",
      "name": { "vi": "Nhật ký hoạt động" },
      "explain": { "vi": "Log của các phiên làm việc trước." },
      "impact": { "vi": "Không ảnh hưởng gì khi sử dụng." }
    },
    {
      "itemId": "vscode.cached-vsix",
      "targets": ["%APPDATA%/Code/CachedExtensionVSIXs"],
      "kind": "cache", "risk": "Safe",
      "name": { "vi": "Bộ cài extension đã tải" },
      "explain": { "vi": "File cài đặt extension được giữ lại sau khi cài." },
      "impact": { "vi": "Extension đã cài vẫn chạy bình thường." }
    }
  ],
  "meta": { "references": ["…"], "testedVersions": ["…"], "lastVerified": "…", "maintainers": ["…"] }
}
```

### 11.2 3ds Max autoback: Known Folder + giữ N bản + phần mở rộng mong đợi

```json
{
  "itemId": "3dsmax.autoback",
  "targets": ["{Documents}/3ds Max 20??/autoback"],
  "kind": "backup",
  "risk": "Warning",
  "filters": { "minAgeDays": 7, "keepNewest": 3, "expectedExtensions": [".max", ".bak"] },
  "name": { "vi": "File tự lưu (Autoback)" },
  "explain": { "vi": "Bản lưu tự động 3ds Max tạo định kỳ để phòng khi phần mềm bị treo." },
  "impact": { "vi": "Mất khả năng khôi phục các bản tự lưu cũ hơn 7 ngày. 3 bản mới nhất luôn được giữ lại." }
}
```

### 11.3 Docker Desktop: handler để dọn, vhdx chỉ đo, relocate qua cài đặt của app

```json
{
  "appId": "docker-desktop",
  "appName": "Docker Desktop",
  "processes": ["Docker Desktop", "com.docker.backend"],
  "services": ["com.docker.service"],
  "items": [
    {
      "itemId": "docker-desktop.build-cache",
      "kind": "cache", "risk": "Warning",
      "action": { "type": "handler", "id": "docker.builderPrune", "params": { "olderThanHours": 168 } },
      "name": { "vi": "Build cache của Docker" },
      "explain": { "vi": "Các lớp trung gian tạo ra khi build image." },
      "impact": { "vi": "Lần build tiếp theo sẽ chậm hơn. Container và volume không bị ảnh hưởng." }
    },
    {
      "itemId": "docker-desktop.disk",
      "targets": ["%LOCALAPPDATA%/Docker/wsl/disk/docker_data.vhdx", "%LOCALAPPDATA%/Docker/wsl/data/ext4.vhdx"],
      "kind": "vmDisk", "risk": "Critical",
      "action": { "type": "handler", "id": "vhd.compact", "params": { "owner": "docker" } },
      "relocate": { "allowed": true, "method": "appSetting",
                    "guide": { "vi": ["Docker Desktop → Settings → Resources → Advanced → Disk image location"] } },
      "name": { "vi": "Ổ đĩa ảo chứa toàn bộ image, container, volume" },
      "explain": { "vi": "File .vhdx chỉ phình to mà không tự co lại, kể cả sau khi đã xóa image." },
      "impact": { "vi": "Không bao giờ xóa file này. Chỉ thu gọn (compact) hoặc di chuyển sang ổ khác." }
    }
  ]
}
```

### 11.4 Telegram: hướng dẫn trong app + bảo vệ phiên đăng nhập

```json
{
  "appId": "telegram",
  "appName": "Telegram Desktop",
  "processes": ["Telegram"],
  "protect": ["%APPDATA%/Telegram Desktop/tdata/key_datas"],
  "items": [
    {
      "itemId": "telegram.media-cache",
      "targets": ["%APPDATA%/Telegram Desktop/tdata/user_data"],
      "kind": "cache", "risk": "Warning",
      "appRunning": "block",
      "action": { "type": "guide",
                  "steps": { "vi": ["Mở Telegram → Cài đặt → Nâng cao → Quản lý bộ nhớ thiết bị", "Bấm \"Xóa tất cả\""] } },
      "name": { "vi": "Ảnh, video, file đã xem" },
      "explain": { "vi": "Bản lưu tạm của media đã mở. Bản gốc vẫn nằm trên máy chủ Telegram." },
      "impact": { "vi": "Lần xem lại sẽ phải tải lại. Không đăng xuất, không mất tin nhắn." }
    }
  ]
}
```

> `tdata` chứa khóa phiên đăng nhập. Xóa nhầm sẽ bị đăng xuất; bị lộ thì có thể mất tài khoản. Cả hai đường dẫn trong ví dụ này cần khảo sát lại theo phiên bản.

### 11.5 Zalo: đa tài khoản, chỉ chọn tay (đường dẫn lấy theo tài liệu gốc, **cần khảo sát**)

```json
{
  "itemId": "zalo.accounts",
  "targets": ["%APPDATA%/ZaloData"],
  "kind": "userData", "risk": "Critical",
  "grouping": { "by": "subfolder", "markActive": "openHandles", "selection": "manual" },
  "relocate": { "allowed": true, "method": "junction", "testedVersions": [] },
  "name": { "vi": "Dữ liệu từng tài khoản Zalo" },
  "explain": { "vi": "Tin nhắn, ảnh, file của mỗi tài khoản từng đăng nhập trên máy này." },
  "impact": { "vi": "Xóa thư mục của một tài khoản sẽ mất toàn bộ lịch sử chat lưu trên máy của tài khoản đó. Chỉ xóa tài khoản không còn dùng." }
}
```

`testedVersions` đang rỗng, nên engine **chưa cho phép** relocate bằng junction (DESIGN §B11).

---

## 12. Danh mục handler (biên dịch trong engine)

| ID | Làm gì | Admin | Sàn rủi ro | Ghi chú |
|---|---|---|---|---|
| `windows.recycleBin.empty` | `SHEmptyRecycleBin` cho ổ được chọn | Không | Warning | Là dữ liệu người dùng đã xóa |
| `windows.update.downloadCache` | Dừng `wuauserv` (+ `bits`) → xóa nội dung `SoftwareDistribution\Download` → khởi động lại | Có | Safe | Luôn khởi động lại dịch vụ trong `finally` |
| `windows.deliveryOptimization.clear` | `Delete-DeliveryOptimizationCache` | Có | Safe | |
| `windows.componentStore.cleanup` | `DISM /Online /Cleanup-Image /StartComponentCleanup` | Có | Warning | Chạy lâu. **Không** dùng `/ResetBase` (làm mất khả năng gỡ bản cập nhật). |
| `docker.builderPrune` | `docker builder prune --filter until=<h>h -f` | Không | Warning | |
| `docker.imagePrune` | `docker image prune -f` (chỉ image dangling) | Không | Warning | Không bao giờ dùng `--volumes` |
| `vhd.compact` | `wsl --shutdown` → compact vhdx (diskpart `compact vdisk`, hoặc `Optimize-VHD` nếu có Hyper-V) | Có | Critical | Bắt buộc đóng Docker/WSL. Hiện cảnh báo nên sao lưu trước. |
| `npm.cacheClean` | `npm cache clean --force` | Không | Safe | |
| `pnpm.storePrune` | `pnpm store prune` | Không | Safe | Xóa trực tiếp store không giải phóng được gì (hardlink) |
| `yarn.cacheClean` | `yarn cache clean` | Không | Safe | |
| `nuget.localsClear` | `dotnet nuget locals <http-cache\|global-packages\|temp> --clear` | Không | Safe / Warning | `global-packages` là Warning (build offline sẽ lỗi cho tới khi restore lại) |
| `pip.cachePurge` | `pip cache purge` | Không | Safe | |
| `gradle.stopDaemons` | `gradle --stop` (bước chuẩn bị trước khi xóa `.gradle/caches`) | Không | Safe | |

**Quy tắc chung cho handler**

- File thực thi được tìm qua `PATH` hoặc đường dẫn cài đặt đã biết. **Không bao giờ** lấy đường dẫn exe từ rule.
- Tham số được ghép vào **mẫu cố định** trong code. Không nối chuỗi từ rule vào lệnh shell.
- Có timeout. Toàn bộ stdout/stderr được ghi vào journal.
- Đo dung lượng trước và sau (bằng lệnh `measure` của handler nếu có, ví dụ `docker system df`, hoặc bằng free space của ổ).
- Thêm handler mới đồng nghĩa với phát hành engine mới. Đây là đánh đổi có chủ đích để đổi lấy an toàn.

---

## 13. Vòng đời rule

0. **Đề xuất** (không cần biết code): mở issue theo mẫu *"Đề xuất hỗ trợ ứng dụng"*, hoặc *"Báo cáo thư mục chiếm dung lượng"* (app tự điền sẵn từ màn hình Khám phá).
1. **Viết**: tạo trong `rules.local/`, chạy `dono-cli rules test my.json` trên máy mình.
2. **Đóng góp**: mở PR sửa `rules/packs/…`, thêm fixture vào `rules/fixtures/<itemId>/`, và điền checklist trong mẫu PR (phiên bản app, ảnh chụp thư mục, kết quả `rules test`).
3. **CI lint** (`DonO.RuleLint`) chặn PR nếu:
   - Sai schema, hoặc `itemId` trùng hay thay đổi.
   - Target có `..`, dùng biến ngoài danh sách trắng, đặt wildcard ở thành phần đầu, bằng gốc, hoặc dùng `scope: folder` mà độ sâu chưa đủ.
   - Target có thể rơi vào vùng cấm (lint mở rộng các biến bằng giá trị mẫu).
   - Thiếu `explain`/`impact` tiếng Việt, hoặc thiếu `references`/`testedVersions`.
   - `risk` thấp hơn sàn của `kind`; `userData` mà không có `selection: manual`.
   - `handler` không tồn tại, hoặc params sai schema.
   - Fixture không cho ra đúng kết quả mong đợi.
4. **Duyệt**: PR thay đổi `targets` hoặc hạ `risk` cần **2 người duyệt** (khi có cộng đồng).
5. **Phát hành**: lên kênh `beta` trước (sàn Warning, không tick sẵn). Sau khi qua E2E trên VM thì chuyển sang `stable`. Maintainer ký manifest bằng khóa offline.
6. **Thu hồi**: thêm vào `revokedItems`, rồi phát hành manifest mới. Không cần chờ phát hành engine.

---

## 14. Bộ rule khởi điểm (đề xuất)

Ký hiệu: ✓ đường dẫn phổ biến, đã biết. **?** cần khảo sát trên máy thật trước khi viết rule.

| Nhóm | Mục | Kind | Rủi ro | Xử lý | Ghi chú |
|---|---|---|---|---|---|
| Hệ thống | `%TEMP%` của user ✓ | temp | Safe | delete, `minAgeDays: 1`, `skipLocked` | |
| | `C:\Windows\Temp` ✓ | temp | Safe | delete (admin), `minAgeDays: 1` | |
| | Bộ đệm Windows Update ✓ | updateCache | Safe | handler | |
| | Delivery Optimization ✓ | updateCache | Safe | handler | |
| | WER, `%LOCALAPPDATA%\CrashDumps`, `C:\Windows\Minidump` ✓ | crashDump | Safe | delete | Mất dữ liệu chẩn đoán lỗi |
| | `C:\Windows\MEMORY.DMP`, `LiveKernelReports` ✓ | crashDump | Safe | delete (admin) | Thường vài GB |
| | Thumbnail cache (`thumbcache_*.db`) ✓ | cache | Safe | delete, `skipLocked` | Explorer tự tạo lại |
| | `%LOCALAPPDATA%\D3DSCache`, NVIDIA `DXCache`/`GLCache` ✓ | shaderCache | Safe | delete | Game lần đầu có thể giật nhẹ |
| | Thùng rác ✓ | userData | Warning | handler | |
| | WinSxS ✓ | — | Warning | handler DISM | Không bao giờ xóa trực tiếp |
| | `Windows.old`, `$WINDOWS.~BT` ✓ | oldVersion | Critical | guide (Storage Sense) | Mất khả năng quay về bản Windows trước |
| | `hiberfil.sys` ✓ | — | Critical | guide (`powercfg /h off`) | Tắt cả ngủ đông và Fast Startup |
| | `C:\Windows\Installer`, `ProgramData\Package Cache` ✓ | — | **CẤM** | — | Vùng cấm cứng |
| Trình duyệt | Chrome / Edge / Cốc Cốc / Brave: cache theo profile ✓ | cache | Safe | template `chromium.profileCache` | Cần đóng trình duyệt |
| | Service Worker CacheStorage ✓ | offlineData | Critical | delete, chọn tay | Web app mất dữ liệu offline |
| | Cookies, mật khẩu, lịch sử, Local Storage, IndexedDB ✓ | — | **CẤM** | — | `protect` trong template |
| Lập trình | npm `%LOCALAPPDATA%\npm-cache` ✓ | packageCache | Safe | handler `npm.cacheClean` | |
| | pnpm store, Yarn cache ✓ | packageCache | Safe | handler | Hardlink |
| | NuGet `%LOCALAPPDATA%\NuGet\v3-cache` ✓ | packageCache | Safe | delete | |
| | NuGet `%USERPROFILE%\.nuget\packages` ✓ | packageCache | Warning | handler `nuget.localsClear` | |
| | Gradle `%USERPROFILE%\.gradle\caches` ✓ | packageCache | Warning | `gradle.stopDaemons` rồi delete | |
| | Gradle wrapper `dists` cũ ✓ | oldVersion | Warning | template `versioned.keepLatest`, giữ 2 | |
| | Maven `%USERPROFILE%\.m2\repository` ✓ | packageCache | Warning | delete | |
| | pip `%LOCALAPPDATA%\pip\Cache` ✓ | packageCache | Safe | handler | |
| | VS Code cache, log ✓ | cache, log | Safe | template | |
| | Visual Studio `ComponentModelCache` ✓ | cache | Safe | delete | VS phải đóng |
| | JetBrains / Android Studio: caches, log, phiên bản cũ ✓ | cache, oldVersion | Safe / Warning | template `jetbrains.ide` | |
| | Android SDK `system-images` ✓ | packageCache | Warning | delete | Tải lại qua SDK Manager |
| | Android AVD `%USERPROFILE%\.android\avd` ✓ | vmDisk | Critical | relocate / guide | Mất dữ liệu máy ảo |
| | Docker build cache, image dangling ✓ | cache | Warning | handler | |
| | Docker / WSL `.vhdx` ✓ | vmDisk | Critical | handler compact / relocate | |
| | Artifact dự án ✓ | buildArtifact | Warning | quét dự án | §10 |
| 3D / Đồ họa / Video | 3ds Max autoback ✓ | backup | Warning | `minAgeDays: 7`, `keepNewest: 3` | Ví dụ §11.2 |
| | Thư mục temp của 3ds Max **?** | temp | Safe | delete | |
| | Adobe Media Cache (`%APPDATA%\Adobe\Common\Media Cache Files`) ✓ | cache | Safe | delete, `block` | Vị trí có thể đổi trong Preferences, cần resolver config **?** |
| | Photoshop Temp (`%TEMP%\Photoshop Temp*`) ✓ | temp | Warning | delete, `block` | Đây là scratch đang dùng nếu PS còn mở |
| | AutoCAD autosave `.sv$` trong `%TEMP%` ✓ | backup | Warning | `minAgeDays: 7` | Đây là bản cứu hộ |
| | SketchUp, D5 Render, Lumion, Corona, V-Ray, Chaos: cache **?** | cache | Safe / Warning | | Cần khảo sát |
| | CapCut cache **?** | cache | Safe | | |
| | CapCut drafts / dự án **?** | userData | Critical | relocate, `protect` | Nằm sát cache, rất dễ nhầm |
| | DaVinci Resolve render cache **?** | cache | Safe | guide ("Delete Render Cache") | |
| OTT / Chat | Telegram media cache **?** | cache | Warning | guide | Ví dụ §11.4 |
| | Zalo cache ảnh/video **?** | cache | Warning | | |
| | Zalo dữ liệu theo tài khoản **?** | userData | Critical | grouping chọn tay, relocate | Ví dụ §11.5 |
| | WeChat `Documents\WeChat Files\<id>\FileStorage\Cache` **?** | cache | Warning | | `FileStorage\File` là userData |
| | Discord, Slack ✓ | cache | Safe | template `electron.appCache` | |
| | Microsoft Teams mới (`Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams`) ✓ | cache | Warning | delete, `block` | resolver `appx` |
| | WhatsApp, Viber, KakaoTalk **?** | | | | Bản Store dùng resolver `appx` |
| Văn phòng | Office Document Cache (`Office\16.0\OfficeFileCache`) ✓ | offlineData | Critical | guide | Có thể chứa thay đổi chưa đồng bộ lên cloud |
| | Outlook `.ost` ✓ | offlineData | Critical | guide | `.pst` thuộc vùng cấm |
| | OneDrive ✓ | — | **CẤM xóa** | Giai đoạn 3: handler "Free up space" (bỏ ghim, không xóa) | |
| | MISA, HTKK: backup / log **?** | backup, log | Warning | `keepNewest` | |
| Game / Giả lập | Steam shader cache (resolver Registry `SteamPath`) ✓ | shaderCache | Safe | delete | |
| | Bộ cài driver sót lại `C:\NVIDIA`, `C:\AMD` ✓ | updateCache | Warning | delete (admin) | |
| | BlueStacks / LDPlayer / Nox: ổ đĩa ảo **?** | vmDisk | Critical | relocate / guide | Dữ liệu game nằm trong máy ảo |
| Chung | Dữ liệu sót lại của app đã gỡ | leftover | Warning | Discovery + đối chiếu Uninstall registry | Thường là khoản lớn, dễ bị quên |
| | Thư mục có `CACHEDIR.TAG` | cache | Warning | Discovery | Chuẩn đánh dấu thư mục cache mà nhiều công cụ dùng |
