using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;
using Selcuk.Otomasyon.BolumKurul.Sozlesme;

namespace Selcuk.Otomasyon.BolumKurul.Pages.Uye;

/// <summary>Bölümün planlanmış toplantılarının gündemi (yetki: bolum_kurulu_uyesi).</summary>
public class GundemModel(IBolumKurulVeriKaynagi veri, IOptions<ToplantiSartlari> sartlar) : PageModel
{
    public ToplantiSartlari Sartlar => sartlar.Value;

    /// <summary>Melez modda kurul üyeleri; doluysa üye sayısı ve yeter sayı gösterilir.</summary>
    public IReadOnlyList<KurulUyesi>? Uyeler { get; private set; }

    public IReadOnlyList<Toplanti> Toplantilar { get; private set; } = [];

    public async Task OnGetAsync()
    {
        Uyeler = await veri.KurulUyeleriAsync(HttpContext.RequestAborted);
        Toplantilar = [.. (await veri.ToplantilarAsync(HttpContext.RequestAborted))
            .Where(t => t.Durum == ToplantiDurumu.Planlandi).OrderBy(t => t.Tarih)
            .Select(t => Uyeler is { Count: > 0 } ? t with { UyeSayisi = Uyeler.Count } : t)];
    }
}
