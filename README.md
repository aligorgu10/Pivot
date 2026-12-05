<p align="center">
  <img src="docs/logo.png" width="120" alt="Pivot">
</p>

<h1 align="center">Pivot</h1>
<p align="center">Oyuncular için hepsi bir arada yardımcı · Windows 10 / 11</p>

<p align="center">
  <a href="https://github.com/aligorgu10/Pivot/releases/latest/download/Pivot.exe"><b>⬇ Pivot'u İndir</b></a>
  &nbsp;·&nbsp;
  <a href="https://aligorgu10.github.io/Pivot/">Tanıtım sayfası</a>
</p>

---

## Özellikler
- **Oyun Modu:** yüksek performans güç planı, Windows Oyun Modu, arka plan kaydını kapatma, arka plan uygulamalarını yavaşlatma
- **Görüntü filtresi:** parlaklık, kontrast, gamma, renk sıcaklığı, renk canlılığı (NVIDIA), canlı önizleme
- **Crosshair:** ekranın ortasına kendi nişangahın
- **Çözünürlük:** gerdirilmiş (stretched) profiller, çoklu monitör, 15 saniyelik güvenli onay
- **Ses:** ses değiştirici, seslendirme ve komik sesler (VB-Cable ile oyuna/Discord'a gider)
- **Göz koruma**, **profiller**, **temalar**

## Güvenli mi?
- Oyunların içine girmez, oyun belleğini okumaz, oyunların üstüne çizim yapmaz.
- Yönetici izni istemez; kayıt defterinde sadece kullanıcı ayarlarına (HKCU) dokunur.
- Kapatınca değiştirdiği her ayarı geri alır.

## Kurulum
1. [Pivot.exe](https://github.com/aligorgu10/Pivot/releases/latest/download/Pivot.exe)'yi indir.
2. Çift tıkla.
3. Mavi Windows uyarısı çıkarsa **Ek bilgi** → **Yine de çalıştır**. (Program imzalı olmadığı için çıkar.)

Başlat menüsü ve masaüstü kısayolu isteyenler için: [PivotKurulum.exe](https://github.com/aligorgu10/Pivot/releases/latest/download/PivotKurulum.exe)

## Donanım
| Özellik | NVIDIA | AMD / Intel |
|---|---|---|
| Oyun Modu, Crosshair, Göz koruma, Profiller | ✓ | ✓ |
| Parlaklık, kontrast, gamma, sıcaklık | ✓ | ✓ |
| Renk canlılığı | ✓ | ✗ |
| Monitörün desteklediği çözünürlükler | ✓ | ✓ |
| Listede olmayan özel çözünürlük | ✓ | ✗ |
| Ses değiştirici (VB-Cable gerekli) | ✓ | ✓ |

## Derleme (geliştiriciler için)
.NET 8 SDK gerekir.
```
dotnet build
```
Dağıtım paketi: `powershell -ExecutionPolicy Bypass -File Kurulum\derle.ps1` → `Dagitim\`
Yeni sürüm yayınlamak: `powershell -ExecutionPolicy Bypass -File Yayinla.ps1`

## İletişim
Discord: **xrelann**
