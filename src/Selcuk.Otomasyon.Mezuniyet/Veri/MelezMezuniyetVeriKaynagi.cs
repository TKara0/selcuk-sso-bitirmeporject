using Selcuk.Otomasyon.Mezuniyet.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.Mezuniyet.Veri;

/// <summary>
/// "Melez" veri kaynağı: yalnızca "Mezuniyet durumum"daki GNO ve mezuniyet uygunluğu fakülte test API'sinden
/// (kurumsal öğrencinin kendi ogrenci_no'su); diğer her şey Mock ile aynıdır.
/// </summary>
public sealed class MelezMezuniyetVeriKaynagi(
    MockMezuniyetVeriKaynagi ornek,
    FakulteApiIstemcisi api,
    FakulteApiAyarlari ayarlar,
    FakulteVeriBildirimi bildirim,
    IHttpContextAccessor httpContextAccessor) : IMezuniyetVeriKaynagi
{
    public Task<IReadOnlyList<MezuniyetAdayi>> DurumumAsync(CancellationToken cancellationToken = default) =>
        ornek.DurumumAsync(cancellationToken);

    public Task<IReadOnlyList<IlisikKesmeBirimi>> IlisikKesmeAsync(CancellationToken cancellationToken = default) =>
        ornek.IlisikKesmeAsync(cancellationToken);

    public Task<IReadOnlyList<MezuniyetAdayi>> AdaylarAsync(MezuniyetDurumu? durum, CancellationToken cancellationToken = default) =>
        ornek.AdaylarAsync(durum, cancellationToken);

    public Task<IReadOnlyList<MezuniyetAdayi>> FakulteListeleriAsync(CancellationToken cancellationToken = default) =>
        ornek.FakulteListeleriAsync(cancellationToken);

    public async Task<FakulteMezuniyetBilgisi?> FakulteBilgisiAsync(CancellationToken cancellationToken = default)
    {
        var kullanici = httpContextAccessor.HttpContext?.User
            ?? throw new InvalidOperationException("İstek dışında veri okunamaz.");
        if (!ayarlar.Etkin || KullaniciKapsami.Oku(kullanici).OgrenciNo is not { } ogrenciNo)
        {
            return null;
        }

        var sonuc = await api.GetOgrenciAsync(ogrenciNo, cancellationToken);
        if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
        {
            bildirim.Ulasilamiyor();
            return null;
        }

        bildirim.Fakulteden();
        return sonuc.Veri is { } o ? new FakulteMezuniyetBilgisi(o.Gano, o.MezunOlabilir) : null;
    }
}
