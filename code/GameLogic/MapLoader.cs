namespace SlackStrategyGame.GameLogic;

public static class MapLoader
{
    public static Map Load()
    {
        var map = new Map();

        // ── Provinces (row, col in overview grid) ────────────────────────
        var tirEoghain = Prov(map, "Tír Eoghain", "TIR", 1, 2, TerrainType.Mountain);
        var ulaidh     = Prov(map, "Ulaidh",       "ULA", 0, 4, TerrainType.Plain);
        var dalFiatach = Prov(map, "Dál Fiatach",  "DAL", 0, 5, TerrainType.Coast);
        var breifne    = Prov(map, "Breifne",       "BRE", 2, 3, TerrainType.Forest);
        var connacht   = Prov(map, "Connacht",      "CON", 3, 1, TerrainType.Plain);
        var meath      = Prov(map, "Meath",         "MEA", 2, 4, TerrainType.Plain);
        var leinster   = Prov(map, "Leinster",      "LEI", 4, 4, TerrainType.Plain);
        var osraighe   = Prov(map, "Osraighe",      "OSR", 4, 3, TerrainType.Forest);
        var munster    = Prov(map, "Munster",       "MUN", 5, 2, TerrainType.Plain);

        // ── Tír Eoghain — 4 tuatha × 5 TC = 20 TC ───────────────────────
        var (cenE_l, cenE_n, cenE_s, cenE_w, cenE_e) = T5(map, tirEoghain, "Cenél nEógain", TerrainType.Mountain);
        var (fern_l, fern_n, fern_s, fern_w, fern_e) = T5(map, tirEoghain, "Fernmag",       TerrainType.Mountain);
        var (airg_l, airg_n, airg_s, airg_w, airg_e) = T5(map, tirEoghain, "Airgialla",     TerrainType.Plain);
        var (tei_l,  tei_n,  tei_s,  tei_w,  tei_e)  = T5(map, tirEoghain, "Tír Eoghain Íochtarach", TerrainType.Plain);
        // 2×2 arrangement: CenélE=NW, Fernmag=NE, Airgialla=SW, TírEI=SE
        CB(cenE_e, fern_w, 1.5); CB(cenE_s, airg_n, 1.5);
        CB(fern_s, tei_n,  1.5); CB(airg_e, tei_w,  1.5);
        // Seed Uí Néill ownership of all Tír Eoghain TCs
        foreach (var tc in tirEoghain.AllTCs()) tc.OwnedByFactionId = "Uí Néill";

        // ── Ulaidh — 3 tuatha × 5 TC = 15 TC ────────────────────────────
        var (dalnar_l, dalnar_n, dalnar_s, dalnar_w, dalnar_e) = T5(map, ulaidh, "Dál nAraide",    TerrainType.Plain);
        var (uiech_l,  uiech_n,  uiech_s,  uiech_w,  uiech_e) = T5(map, ulaidh, "Uí Echach Coba", TerrainType.Plain);
        var (lethc_l,  lethc_n,  lethc_s,  lethc_w,  lethc_e) = T5(map, ulaidh, "Leth Cathail",   TerrainType.Coast);
        CB(dalnar_s, uiech_n, 1.5); CB(uiech_s, lethc_n, 1.5);

        // ── Dál Fiatach — 2 tuatha × 5 TC = 10 TC ───────────────────────
        var (dalft_l, dalft_n, dalft_s, dalft_w, dalft_e)        = T5(map, dalFiatach, "Dál Fiatach Thuaidh", TerrainType.Coast);
        var (uiblaith_l, uiblaith_n, uiblaith_s, uiblaith_w, uiblaith_e) = T5(map, dalFiatach, "Uí Blaithmaic", TerrainType.Coast);
        CB(dalft_s, uiblaith_n, 1.5);

        // ── Breifne — 3 tuatha × 5 TC = 15 TC ───────────────────────────
        var (bur_l, bur_n, bur_s, bur_w, bur_e)       = T5(map, breifne, "Breifne Uí Ruairc",      TerrainType.Forest);
        var (burag_l, burag_n, burag_s, burag_w, burag_e) = T5(map, breifne, "Breifne Uí Raghallaigh", TerrainType.Forest);
        var (meol_l, meol_n, meol_s, meol_w, meol_e)   = T5(map, breifne, "Muintir Eolais",         TerrainType.Plain);
        CB(bur_s, burag_n, 1.5); CB(burag_s, meol_n, 1.5);

        // ── Connacht — 5 tuatha × 5 TC = 25 TC ──────────────────────────
        var (uif_l,  uif_n,  uif_s,  uif_w,  uif_e)  = T5(map, connacht, "Uí Fiachrach Muaidhe", TerrainType.Coast);
        var (tirf_l, tirf_n, tirf_s, tirf_w, tirf_e) = T5(map, connacht, "Tír Fiachrach",        TerrainType.Coast);
        var (ubr_l,  ubr_n,  ubr_s,  ubr_w,  ubr_e)  = T5(map, connacht, "Uí Briúin Seola",      TerrainType.Plain);
        var (msei_l, msei_n, msei_s, msei_w, msei_e)  = T5(map, connacht, "Maigh Seola",           TerrainType.Plain);
        var (umai_l, umai_n, umai_s, umai_w, umai_e)  = T5(map, connacht, "Uí Maine",              TerrainType.Plain);
        CB(uif_s, ubr_n, 1.5); CB(tirf_e, ubr_w, 1.5);
        CB(ubr_s, msei_n, 1.5); CB(msei_e, umai_w, 1.5);

        // ── Meath — 5 tuatha × 6 TC = 30 TC ─────────────────────────────
        var (cc_l, cc_n, cc_s, cc_w, cc_e, cc_im)     = T6(map, meath, "Clann Cholmáin",    TerrainType.Plain);
        var (mt_l, mt_n, mt_s, mt_w, mt_e, mt_im)     = T6(map, meath, "Muintir Thadgáin",  TerrainType.Plain);
        var (sil_l, sil_n, sil_s, sil_w, sil_e, sil_im) = T6(map, meath, "Síl nÁedo Sláine", TerrainType.Plain);
        var (brg_l, brg_n, brg_s, brg_w, brg_e, brg_im) = T6(map, meath, "Southern Brega",   TerrainType.Plain);
        var (log_l, log_n, log_s, log_w, log_e, log_im) = T6(map, meath, "Lóigis",            TerrainType.Plain);
        CB(cc_e, mt_w, 1.5); CB(cc_s, sil_n, 1.5);
        CB(mt_s, brg_n, 1.5); CB(sil_e, brg_w, 1.5); CB(sil_s, log_n, 1.5);

        // ── Leinster — 4 tuatha × 6 TC = 24 TC ──────────────────────────
        var (udun_l, udun_n, udun_s, udun_w, udun_e, udun_im)       = T6(map, leinster, "Uí Dúnlainge",    TerrainType.Plain);
        var (uchein_l, uchein_n, uchein_s, uchein_w, uchein_e, uchein_im) = T6(map, leinster, "Uí Cheinnselaig", TerrainType.Plain);
        var (ufailg_l, ufailg_n, ufailg_s, ufailg_w, ufailg_e, ufailg_im) = T6(map, leinster, "Uí Failge",      TerrainType.Forest);
        var (umuir_l, umuir_n, umuir_s, umuir_w, umuir_e, umuir_im) = T6(map, leinster, "Uí Muiredaig",   TerrainType.Plain);
        CB(udun_s, umuir_n, 1.5); CB(ufailg_e, umuir_w, 1.5); CB(umuir_s, uchein_n, 1.5);

        // ── Osraighe — 3 tuatha (6+5+5) = 16 TC ─────────────────────────
        var (udua_l, udua_n, udua_s, udua_w, udua_e, udua_im)   = T6(map, osraighe, "Uí Duach",      TerrainType.Forest);
        var (uriag_l, uriag_n, uriag_s, uriag_w, uriag_e)       = T5(map, osraighe, "Uí Riagáin",    TerrainType.Forest);
        var (ucear_l, ucear_n, ucear_s, ucear_w, ucear_e)        = T5(map, osraighe, "Uí Cearbhaill", TerrainType.Plain);
        CB(udua_s, uriag_n, 1.5); CB(uriag_s, ucear_n, 1.5);

        // ── Munster — 5 tuatha × 5 TC = 25 TC ───────────────────────────
        var (thom_l, thom_n, thom_s, thom_w, thom_e) = T5(map, munster, "Thomond",        TerrainType.Plain);
        var (uifid_l, uifid_n, uifid_s, uifid_w, uifid_e) = T5(map, munster, "Uí Fidgenti",  TerrainType.Plain);
        var (ormon_l, ormon_n, ormon_s, ormon_w, ormon_e) = T5(map, munster, "Ormond",        TerrainType.Plain);
        var (corc_l, corc_n, corc_s, corc_w, corc_e) = T5(map, munster, "Corca Baiscinn", TerrainType.Coast);
        var (desm_l, desm_n, desm_s, desm_w, desm_e) = T5(map, munster, "Desmond",        TerrainType.Mountain);
        CB(thom_e, uifid_w, 1.5); CB(uifid_e, ormon_w, 1.5);
        CB(thom_s, corc_n, 1.5); CB(corc_e, desm_w, 1.5); CB(uifid_s, desm_n, 1.5);

        // ── Inter-province connections (2.0d) ────────────────────────────
        CB(fern_e,    dalnar_w, 2.0);  // Tír Eoghain ↔ Ulaidh
        CB(tei_e,     dalft_w,  2.0);  // Tír Eoghain ↔ Dál Fiatach
        CB(airg_s,    bur_n,    2.0);  // Tír Eoghain ↔ Breifne
        CB(tei_w,     uif_e,    2.0);  // Tír Eoghain ↔ Connacht
        CB(lethc_e,   uiblaith_w, 2.0); // Ulaidh ↔ Dál Fiatach
        CB(bur_w,     uif_e,    2.0);  // Breifne ↔ Connacht
        CB(meol_e,    cc_n,     2.0);  // Breifne ↔ Meath
        CB(umai_e,    cc_w,     2.0);  // Connacht ↔ Meath
        CB(msei_s,    thom_n,   2.0);  // Connacht ↔ Munster
        CB(log_s,     udun_n,   2.0);  // Meath ↔ Leinster
        CB(sil_s,     umuir_n,  2.0);  // Meath ↔ Leinster (second crossing)
        CB(log_w,     udua_e,   2.0);  // Meath ↔ Osraighe
        CB(ufailg_w,  uriag_e,  2.0);  // Leinster ↔ Osraighe
        CB(ucear_s,   ormon_n,  2.0);  // Osraighe ↔ Munster
        CB(uchein_s,  desm_n,   2.0);  // Leinster ↔ Munster

        return map;
    }

    // ── Helpers ──────────────────────────────────────────────────────────

    static Province Prov(Map map, string name, string abbrev, int row, int col, TerrainType terrain)
    {
        var p = new Province(name, abbrev, row, col, terrain);
        map.AddProvince(p);
        return p;
    }

    static (Region lar, Region n, Region s, Region w, Region e)
        T5(Map map, Province province, string tuathName, TerrainType terrain)
    {
        var tuath = new Tuath(tuathName, province);
        map.AddTuath(tuath);

        var lar = TC(map, tuath, $"{tuathName} Lár",    terrain);
        var n   = TC(map, tuath, $"{tuathName} Thuaidh", terrain);
        var s   = TC(map, tuath, $"{tuathName} Theas",   terrain);
        var w   = TC(map, tuath, $"{tuathName} Thiar",   terrain);
        var e   = TC(map, tuath, $"{tuathName} Thoir",   terrain);

        CB(lar, n, 1.0); CB(lar, s, 1.0); CB(lar, w, 1.0); CB(lar, e, 1.0);
        CB(n, e, 1.0); CB(e, s, 1.0); CB(s, w, 1.0); CB(w, n, 1.0);

        return (lar, n, s, w, e);
    }

    static (Region lar, Region n, Region s, Region w, Region e, Region im)
        T6(Map map, Province province, string tuathName, TerrainType terrain)
    {
        var tuath = new Tuath(tuathName, province);
        map.AddTuath(tuath);

        var lar = TC(map, tuath, $"{tuathName} Lár",    terrain);
        var n   = TC(map, tuath, $"{tuathName} Thuaidh", terrain);
        var s   = TC(map, tuath, $"{tuathName} Theas",   terrain);
        var w   = TC(map, tuath, $"{tuathName} Thiar",   terrain);
        var e   = TC(map, tuath, $"{tuathName} Thoir",   terrain);
        var im  = TC(map, tuath, $"{tuathName} Imill",   terrain);

        CB(lar, n, 1.0); CB(lar, s, 1.0); CB(lar, w, 1.0); CB(lar, e, 1.0); CB(lar, im, 1.0);
        CB(n, e, 1.0); CB(e, s, 1.0); CB(s, w, 1.0); CB(w, n, 1.0);
        CB(n, im, 1.0); CB(e, im, 1.0);

        return (lar, n, s, w, e, im);
    }

    static Region TC(Map map, Tuath tuath, string name, TerrainType terrain)
    {
        var tc = new Region(name, terrain, tuath);
        tuath.TrichaCeata.Add(tc);
        map.AddRegion(tc);
        return tc;
    }

    static void CB(Region a, Region b, double days)
    {
        a.AddNeighbor(b, days);
        b.AddNeighbor(a, days);
    }
}
