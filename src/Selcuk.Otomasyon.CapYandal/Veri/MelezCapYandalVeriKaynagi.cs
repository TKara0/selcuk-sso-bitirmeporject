using Selcuk.Otomasyon.CapYandal.Sozlesme;
using Selcuk.Otomasyon.Ortak;

namespace Selcuk.Otomasyon.CapYandal.Veri;

/// <summary>
/// "Melez" veri kaynağı: başvuran öğrencinin GNO ve sınıfı (sicili olan personelin ekranlarında, kendi bölümünün
/// programlarındaki kayıtlar için) ve öğrencinin kendi GNO'su fakülte test API'sinden; başvuru ve ilerleme kayıtları
/// örnek veriden. Kapsam örnek verininkiyle aynıdır (kayıtlar Mock'tan süzülür).
/// </summary>
public sealed class MelezCapYandalVeriKaynagi(
    MockCapYandalVeriKaynagi ornek,
    FakulteApiIstemcisi api,
    FakulteApiAyarlari ayarlar,
    FakulteVeriBildirimi bildirim,
    IHttpContextAccessor httpContextAccessor) : ICapYandalVeriKaynagi
{
    private KullaniciKapsami Kapsam => KullaniciKapsami.Oku(
        httpContextAccessor.HttpContext?.User ?? throw new InvalidOperationException("İstek dışında veri okunamaz."));

    public Task<IReadOnlyList<CapProgrami>> ProgramlarAsync(CancellationToken cancellationToken = default) =>
        ornek.ProgramlarAsync(cancellationToken);

    public Task<IReadOnlyList<AkademikBilgi>> AkademikBilgimAsync(CancellationToken cancellationToken = default) =>
        ornek.AkademikBilgimAsync(cancellationToken);

    public Task<IReadOnlyList<CapBasvurusu>> BasvurularimAsync(CancellationToken cancellationToken = default) =>
        ornek.BasvurularimAsync(cancellationToken);

    public Task<IReadOnlyList<ProgramIlerlemesi>> IlerlememAsync(CancellationToken cancellationToken = default) =>
        ornek.IlerlememAsync(cancellationToken);

    public Task<IReadOnlyList<CapBasvurusu>> BasvurularAsync(CapDurumu? durum, CancellationToken cancellationToken = default) =>
        ornek.BasvurularAsync(durum, cancellationToken);

    public Task<IReadOnlyList<ProgramIlerlemesi>> ProgramdakiOgrencilerAsync(CancellationToken cancellationToken = default) =>
        ornek.ProgramdakiOgrencilerAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<string, FakulteOgrenciBilgisi>?> BasvuranBilgileriAsync(
        IReadOnlyList<string> ogrenciNolari, CancellationToken cancellationToken = default)
    {
        if (!ayarlar.Etkin || Kapsam.Sicil is null)
        {
            return null;
        }

        var bilgiler = new Dictionary<string, FakulteOgrenciBilgisi>(StringComparer.Ordinal);
        foreach (var no in ogrenciNolari.Distinct(StringComparer.Ordinal))
        {
            var sonuc = await api.GetOgrenciAsync(no, cancellationToken);
            if (sonuc.Durum == FakulteDurumu.Ulasilamiyor)
            {
                bildirim.Ulasilamiyor();
                return null;
            }

            if (sonuc.Veri is { } ogrenci)
            {
                bilgiler[no] = new FakulteOgrenciBilgisi(ogrenci.Gano, ogrenci.Sinif);
            }
        }

        bildirim.Fakulteden();
        return bilgiler;
    }

    public async Task<decimal?> FakulteGnomAsync(CancellationToken cancellationToken = default)
    {
        if (!ayarlar.Etkin || Kapsam.OgrenciNo is not { } ogrenciNo)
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
        return sonuc.Veri?.Gano;
    }
}
