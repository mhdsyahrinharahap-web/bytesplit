# ByteSplit

Download manager HTTP/HTTPS **native** untuk Windows, dibangun dengan C# (.NET 8 Windows Forms) tanpa WebView maupun Electron. ByteSplit memecah berkas menjadi beberapa segmen paralel agar unduhan lebih cepat, sekaligus tetap ringan dipakai di laptop berspesifikasi rendah.

> **Status:** `v2.0.0-beta.2` (Native Windows). Masih tahap beta, jadi bug kecil mungkin masih ada.

## Daftar Isi

- [Fitur](#fitur)
- [Yang Baru di v2.0.0-beta.2](#yang-baru-di-v200-beta2)
- [Instalasi](#instalasi)
- [Menghubungkan Ekstensi Browser](#menghubungkan-ekstensi-browser)
- [Menjalankan dari Source Code](#menjalankan-dari-source-code)

## Fitur

- **Unduhan multi-koneksi (1–16 segmen):** memecah file dengan HTTP Range request dan menulis data langsung ke offset berkas sementara (`.bytesplit.part`).
- **Integrasi ekstensi browser:** menangkap unduhan langsung dari browser dan menampilkan popup unduhan di depan layar.
- **Jeda dan lanjutkan (Pause/Resume):** status dan progres tiap segmen disimpan otomatis di `data/tasks.json`, sehingga unduhan bisa dilanjutkan kapan saja, bahkan setelah aplikasi ditutup.
- **Perbarui tautan kedaluwarsa:** ganti tautan yang sudah kedaluwarsa dengan tautan baru tanpa mengulang dari awal, selama ukuran berkas sama.
- **Pengelompokan folder otomatis:** hasil unduhan diarahkan ke sub-folder kategori `Compressed`, `Documents`, `Music`, `Programs`, `Video`, atau `Other`.
- **Pembatas kecepatan (speed limiter):** batas kecepatan unduh global, pilihannya `Tanpa Batas`, `512 KB/s`, `1 MB/s`, `2 MB/s`, `5 MB/s`, atau `10 MB/s`.
- **System tray:** tetap berjalan di latar belakang saat jendela ditutup selama masih ada unduhan aktif.

## Yang Baru di v2.0.0-beta.2

- **Ekstensi browser Chromium** (Chrome, Edge, Brave) lewat Native Messaging dan jembatan loopback lokal (`127.0.0.1:47892`), lengkap dengan pengiriman cookie, referrer, dan user agent.
- **Dialog unduhan ala IDM** (`AddDownloadForm`) dengan deteksi otomatis ukuran file dan dukungan resume, serta tombol **Mulai Unduh**, **Unduh Nanti**, dan **Batal**.
- **Perlindungan stabilitas:** single-instance mutex, launch lock, antrean permintaan browser yang dibatasi, dan pembatasan pesan error fatal agar proses tidak menumpuk dan tidak menguras memori.
- **Perbaikan build single-file:** IL trimming pada WinForms dinonaktifkan agar runtime lebih stabil.

## Instalasi

Unduh salah satu berkas rilis dari halaman [Releases](https://github.com/mhdsyahrinharahap-web/bytesplit/releases):

| Berkas | Jenis | Kebutuhan |
|---|---|---|
| `ByteSplit-v2.0.0-beta.2-win-x64-portable.exe` | Mandiri (self-contained) | Windows 10/11 64-bit. Tidak perlu memasang .NET Runtime. |
| `ByteSplit-v2.0.0-beta.2-win-x64-lite.exe` | Ringan (framework-dependent) | Windows 10/11 64-bit dan [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0). |

Pilih **portable** kalau ingin langsung jalan, atau **lite** kalau .NET 8 Desktop Runtime sudah terpasang dan kamu ingin berkas yang lebih kecil.

## Menghubungkan Ekstensi Browser

Berlaku untuk Chrome, Edge, dan Brave.

1. Buka halaman ekstensi browser (`chrome://extensions`, `edge://extensions`, atau `brave://extensions`), aktifkan **Developer mode**, klik **Load unpacked**, lalu pilih folder `extension`.
2. Salin **Extension ID** (32 karakter) yang muncul pada kartu ekstensi.
3. Buka aplikasi ByteSplit, klik **Integrasi Browser**, tempel Extension ID, lalu klik **Daftarkan**.
4. Kembali ke browser, klik **Reload** pada ekstensi, dan pastikan popup ekstensi menampilkan status terhubung ke **ByteSplit Desktop**.

## Menjalankan dari Source Code

**Prasyarat**

- Windows 10 atau Windows 11 (64-bit)
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

**Langkah kompilasi**

```bash
git clone https://github.com/mhdsyahrinharahap-web/bytesplit.git
cd bytesplit
dotnet build -c Release
dotnet run -c Release
```
