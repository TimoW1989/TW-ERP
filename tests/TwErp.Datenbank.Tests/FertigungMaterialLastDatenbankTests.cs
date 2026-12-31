using System.Text.Json.Nodes;

namespace TwErp.Datenbank.Tests;

/// <summary>Viele Aufträge und Zuordnungen: Verfolgung (MB56) und Rückmelden (CO11) lesen nur, was zur Charge und zum Auftrag gehört.</summary>
public sealed partial class FertigungMaterialDatenbankTests
{
    /// <summary>
    /// 3.000 abgeschlossene Aufträge mit 12.000 Zuordnungen, 100 davon aus derselben Charge. Gemessen werden Zahl der Abfragen und gelesene Zeilen, nie Sekunden: Die Zahl hängt nicht davon ab, in wie vielen Aufträgen
    /// die Charge steckt, und keine Abfrage geht alle 12.000 Zuordnungen durch (die 3.000 Aufträge liest PostgreSQL auch einmal ganz, weil das billiger ist).
    /// </summary>
    [DatenbankFact]
    public async Task Verfolgung_und_Rueckmelden_lesen_nur_was_zur_Charge_gehoert()
    {
        using var admin = db.Client();
        using var av = Av();
        await Zugang(admin, "LAST-A", 100000m);
        await Zugang(admin, "LAST-B", 100000m);
        async Task<JsonNode> Laufend()
        {
            var x = await Achsen(av, 10);
            await Scan(admin, x, "LAST-A", 1m);
            return await Melden(admin, x, "0010", "Start");
        }
        var vorlage = await Laufend();
        var a = await Laufend();
        var karte = $"{F}/scan/{T(a, "nummer")}";
        const string Weg = $"{F}/chargen/LAST-A/verfolgung";
        async Task Melde(HttpClient c)
        {
            var gang = Gang(await Get(c, $"{A}/{T(a, "nummer")}"), "0010");
            await Post(c, $"{F}/rueckmeldungen", new { schluessel = Guid.NewGuid(), arbeitsgang = T(gang, "id"), stand = I(gang, "version"), art = "Teilmenge", materialgrund = "Probe", zeilen = new[] { Gut(1) } });
        }
        // Einmal warm: Die ersten Aufrufe füllen Zwischenspeicher und legen das Los an.
        async Task<(int Verfolgung, int Karte, int Zuordnen, int Melden)> Zaehlen()
        {
            await Get(admin, Weg);
            await Get(admin, karte);
            await Scan(admin, a, "LAST-B", 1m);
            await Melde(admin);
            return (await Abfragemesser.ZaehlenAsync(db, admin, c => Get(c, Weg)), await Abfragemesser.ZaehlenAsync(db, admin, c => Get(c, karte)),
                await Abfragemesser.ZaehlenAsync(db, admin, c => Scan(c, a, "LAST-B", 1m)), await Abfragemesser.ZaehlenAsync(db, admin, Melde));
        }
        var wenige = await Zaehlen();

        // Berechnete Spalten füllt die Datenbank selbst, deshalb stehen die Spalten einzeln da.
        await db.AusfuehrenAsync($$"""
            do $$
            declare kopf text; zeile text; quelle uuid;
            begin
              select id into quelle from "{p}fertigung".fertigungsauftrag where nummer = '{{T(vorlage, "nummer")}}';
              select string_agg(quote_ident(column_name), ',') into kopf from information_schema.columns where table_schema = '{p}fertigung' and table_name = 'fertigungsauftrag' and is_generated = 'NEVER' and column_name not in ('id', 'nummer', 'status', 'abgleich_offen', 'fertigungslos');
              select string_agg(quote_ident(column_name), ',') into zeile from information_schema.columns where table_schema = '{p}fertigung' and table_name = 'materialeinsatz' and is_generated = 'NEVER' and column_name not in ('id', 'schluessel', 'fertigungsauftrag_id', 'charge');
              execute 'insert into "{p}fertigung".fertigungsauftrag (id, nummer, status, abgleich_offen, ' || kopf || ') select md5(''last'' || g)::uuid, ''L'' || g, ''Abgeschlossen'', false, ' || kopf || ' from "{p}fertigung".fertigungsauftrag, generate_series(1, 3000) g where id = $1' using quelle;
              execute 'insert into "{p}fertigung".materialeinsatz (id, schluessel, fertigungsauftrag_id, charge, ' || zeile || ') select gen_random_uuid(), gen_random_uuid(), md5(''last'' || g)::uuid, case when k = 1 and g <= 100 then ''LAST-A'' else ''LAST-'' || g || ''-'' || k end, ' || zeile || ' from "{p}fertigung".materialeinsatz, generate_series(1, 3000) g, generate_series(1, 4) k where fertigungsauftrag_id = $1' using quelle;
            end $$;
            """);
        try
        {
            await db.AusfuehrenAsync("""vacuum analyze "{p}fertigung".materialeinsatz""");
            await db.AusfuehrenAsync("""vacuum analyze "{p}fertigung".fertigungsauftrag""");
            Assert.Equal(102, Liste(await Get(admin, Weg), "auftraege").Count);
            Assert.Equal(wenige, await Zaehlen());
            foreach (var pfad in new[] { Weg, karte })
            {
                var aufwand = await Abfragemesser.MessenAsync(db, admin, c => Get(c, pfad));
                Assert.All(aufwand.Plaene, p => Assert.True(p.Angefasst < 5_000, $"{pfad}: {p.Angefasst} Zeilen angefasst\n{p.Sql}\n{p.Plan}"));
            }
        }
        finally
        {
            await db.AusfuehrenAsync("""delete from "{p}fertigung".fertigungsauftrag where nummer like 'L%'; analyze "{p}fertigung".fertigungsauftrag; analyze "{p}fertigung".materialeinsatz;""");
        }
    }
}
