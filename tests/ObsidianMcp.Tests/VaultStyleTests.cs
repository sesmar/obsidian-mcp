using System.Text.Json;
using ObsidianMcp.Server.Records;
using ObsidianMcp.Server.Vault;

namespace ObsidianMcp.Tests;

/// <summary>
/// A vault in the style of a Notion export / Obsidian Bases setup: Title Case property names with spaces, a "Filed"
/// checkbox instead of a status, file names as Work Product identifiers, path-style links and text codes
/// ("Matter Number") as fallback relationships. Synthetic data only.
/// </summary>
public sealed class VaultStyleTests : IDisposable
{
    private readonly TestVault _tv = new(copyFrom: EmptyFolder());
    private readonly VaultService _vault;
    private readonly RecordService _records;
    private readonly DocketService _docket;
    private static string Day(int offset) => DocketService.Today.AddDays(offset).ToString("yyyy-MM-dd");

    private static string EmptyFolder()
    {
        var dir = Path.Combine(Path.GetTempPath(), "obsidian-mcp-empty");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private const string Schema = """
    {
      "collections": {
        "client": { "label": "Client", "folder": "Records/Clients", "id_property": "Client ID", "title_property": "Name",
          "path_template": "Records/Clients/{Name}", "required": ["Name"], "status_property": "Active",
          "properties": { "Active": { "type": "boolean" } } },
        "matter": { "label": "Matter", "folder": "Records/Matters", "id_property": "Matter Number", "title_property": "Name",
          "parent_collection": "client", "parent_property": "Client", "parent_key_property": "Client No", "link_style": "path",
          "path_template": "Records/Matters/{Matter Number}", "required": ["Name", "Client"], "status_property": "Status",
          "properties": { "Status": { "type": "enum", "values": ["Inactive", "Active", "Pending"] } } },
        "work_product": { "label": "Work Product", "folder": "Records/Work Product", "id_property": "", "title_property": "Name",
          "parent_collection": "matter", "parent_property": "Matter", "parent_key_property": "Matter Number", "link_style": "path",
          "path_template": "Records/Work Product/{Name}", "template": "Templates/Work Product.md",
          "required": ["Name", "Type", "Matter Number", "File By Date"], "status_property": "",
          "completed_flag_property": "Filed", "protected_properties": ["File By Date"], "record_id_property": "record-id",
          "properties": { "Type": { "type": "enum", "values": ["Office Action", "Notice of Allowance", "Transactional", "Patentability Search"] },
            "File By Date": { "type": "date" }, "Filed": { "type": "boolean", "default": "false" } } }
      },
      "fields": { "type": "Type", "priority": "", "due_date": "File By Date", "target_date": "", "follow_up_date": "",
        "completed_date": "", "next_action": "", "waiting_on": "", "waiting_status": "", "ready_for_filing_status": "",
        "docket_types": ["Office Action", "Notice of Allowance", "Transactional"], "always_active_types": ["Transactional"] },
      "client_reference_folders": ["Reference/Clients - {Name}"],
      "history_sections": ["Outcome", "Analysis"]
    }
    """;

    public VaultStyleTests()
    {
        _tv.Write(".obsidian-mcp/schema.json", Schema);
        _tv.Write("Templates/Work Product.md", "---\nName: null\nType: null\nFiled: false\nMatter Number: null\nMatter: null\nFile By Date: null\nnotion-id: abc\n---\n\n# {{title}}\n\n## Time entries\n");
        _tv.Write("Reference/Clients - Acme/Email Templates.md", "# Email templates\n");
        _tv.Write("Records/Clients/Acme.md", "---\nName: Acme\nActive: true\nClient ID: ' ACME'\n---\n# Acme\n");
        _tv.Write("Records/Matters/ACME-100-A.md", "---\nName: ACME-100-A\nClient No: ACME\nMatter Number: ACME-100-A\nStatus: Active\nTitle: null\nClient: '[[Records/Clients/Acme]]'\n---\n# ACME-100-A\n");
        _tv.Write("Records/Work Product/Office Action- ACME-100-A.md",
            $"---\nName: 'Office Action: ACME-100-A'\nApplication Serial Number: '24711045.5'\nArt Unit: '3658'\nFile By Date: '{Day(5)}'\nFiled: false\nMatter Number: ACME-100-A\nType: Office Action\nMatter: '[[Records/Matters/ACME-100-A]]'\n---\n# Office Action\n\n# Analysis\n\nArgue teaching away.\n\n# Examiner Interview\n\nNone yet.\n");
        // Filed: off the docket. Linked only through the "Matter Number" code.
        _tv.Write("Records/Work Product/Notice of Allowance- ACME-100-A.md",
            $"---\nName: 'Notice of Allowance: ACME-100-A'\nFile By Date: '{Day(-30)}'\nFiled: true\nMatter Number: ACME-100-A\nType: Notice of Allowance\nMatter: null\n---\n# NOA\n\n## Outcome\n\nAllowed.\n");
        // Transactional stays on the docket even when filed; untyped work is "unclassified".
        _tv.Write("Records/Work Product/Agreement.md", "---\nName: Agreement\nFiled: true\nMatter Number: ACME-100-A\nType: Transactional\nMatter: '[[Records/Matters/ACME-100-A]]'\n---\n");
        _tv.Write("Records/Work Product/IT bucket.md", "---\nName: IT bucket\nFiled: false\nMatter Number: ACME-100-A\nType: null\n---\n");
        // Matter whose file name and number disagree; Work Product with a link typed into its code property;
        // allowed but non-docket type (no "unclassified" warning).
        _tv.Write("Records/Matters/ACME-200-A.md", "---\nName: ACME-200-A\nClient No: ACME\nMatter Number: ACME-201-A\nClient: '[[Records/Clients/Acme]]'\n---\n");
        _tv.Write("Records/Work Product/Linked code.md", $"---\nName: Linked code\nFiled: true\nMatter Number: \"[[ACME-100-A]]\"\nType: Office Action\nFile By Date: '{Day(-5)}'\nMatter:\n---\n");
        _tv.Write("Records/Work Product/Search.md", $"---\nName: Search\nFiled: false\nMatter Number: ACME-100-A\nType: Patentability Search\nFile By Date: '{Day(9)}'\nMatter: '[[Records/Matters/ACME-100-A]]'\n---\n");
        // Link and code disagree.
        _tv.Write("Records/Work Product/Mismatch.md", $"---\nName: Mismatch\nFiled: false\nMatter Number: OTHER-1\nType: Office Action\nFile By Date: '{Day(40)}'\nMatter: '[[Records/Matters/ACME-100-A]]'\n---\n");

        var options = _tv.OptionsFor();
        _vault = new VaultService(options);
        _records = new RecordService(_vault, options);
        _docket = new DocketService(_records);
    }

    public void Dispose() => _tv.Dispose();

    private static Dictionary<string, JsonElement> Props(object o) =>
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(o))!;

    [Fact]
    public void Completion_flag_docket_types_and_fallback_relationships()
    {
        var set = _records.Snapshot();
        var noa = set.Require(RecordSchema.WorkProduct, "Notice of Allowance- ACME-100-A");
        Assert.Equal("ACME-100-A", set.Parent(noa)!.Id); // via "Matter Number"; the link is null
        Assert.Equal("ACME", set.Ancestor(noa, RecordSchema.Client)!.Id); // client id is trimmed

        var (docket, _) = _docket.Query(new DocketQuery());
        Assert.Equal(["Agreement", "Mismatch", "Office Action- ACME-100-A"], docket.Select(i => i.Id).Order());
        Assert.Equal("Open", docket.Single(i => i.Id == "Mismatch").Status);

        var (all, _) = _docket.Query(new DocketQuery { IncludeCompleted = true });
        Assert.Equal("Filed", all.Single(i => i.Id.StartsWith("Notice")).Status);
    }

    [Fact]
    public void Exceptions_report_vault_inconsistencies()
    {
        var issues = _docket.Exceptions();
        Assert.Contains(issues, i => i.Code == "parent_link_missing" && i.RecordId!.StartsWith("Notice"));
        Assert.Contains(issues, i => i.Code == "parent_mismatch" && i.RecordId == "Mismatch");
        Assert.Contains(issues, i => i.Code == "unclassified" && i.RecordId == "IT bucket");
        Assert.Contains(issues, i => i.Code == "untrimmed_value" && i.RecordId == "ACME");
        Assert.Contains(issues, i => i.Code == "id_filename_mismatch" && i.Path == "Records/Matters/ACME-200-A.md");
        Assert.Contains(issues, i => i.Code == "link_in_code_property" && i.RecordId == "Linked code");
        Assert.DoesNotContain(issues, i => i.Code == "unresolved_parent" && i.RecordId == "Linked code"); // the link is tolerated
        Assert.DoesNotContain(issues, i => i.Code == "unclassified" && i.RecordId == "Search");
        Assert.Equal("ACME-100-A", _records.Snapshot().Parent(_records.Snapshot().Require(RecordSchema.WorkProduct, "Linked code"))?.Id);
    }

    [Fact]
    public async Task Creates_records_like_the_vault_forms()
    {
        var p = Props(new Dictionary<string, object>
            { ["Name"] = "Office Action 20261201: ACME-100-A", ["Type"] = "office action", ["File By Date"] = Day(60) });
        var first = await _records.CreateRecord(RecordSchema.WorkProduct, "ACME-100-A", p, null, WriteOptions.Default);
        Assert.Equal("Records/Work Product/Office Action 20261201- ACME-100-A.md", first.Path);

        var note = _vault.GetNote(first.Path);
        Assert.Equal("[[Records/Matters/ACME-100-A]]", note.Properties["Matter"]);
        Assert.Equal("ACME-100-A", note.Properties["Matter Number"]);
        Assert.Equal("Office Action", note.Properties["Type"]);
        Assert.Equal("false", note.Properties["Filed"]);
        Assert.True(Guid.TryParse((string)note.Properties["record-id"]!, out _));
        Assert.False(note.Properties.ContainsKey("notion-id")); // identifiers are never copied from templates
        Assert.Contains("# Office Action 20261201: ACME-100-A", note.Content);

        var second = await _records.CreateRecord(RecordSchema.WorkProduct, "ACME-100-A", p, null, WriteOptions.Default);
        Assert.Equal("Records/Work Product/Office Action 20261201- ACME-100-A (2).md", second.Path);
    }

    [Fact]
    public async Task Property_updates_keep_every_other_line_byte_for_byte()
    {
        const string path = "Records/Work Product/Office Action- ACME-100-A.md";
        var before = _tv.Read(path);
        await _records.UpdateRecord(RecordSchema.WorkProduct, "Office Action- ACME-100-A",
            new Dictionary<string, object?> { ["Examiner"] = "true" }, null, WriteOptions.Default, "test");
        var after = _tv.Read(path);

        var added = after.Split('\n').Except(before.Split('\n')).ToList();
        Assert.Equal(["Examiner: 'true'"], added); // a string that looks like a boolean stays a string
        Assert.Contains("Application Serial Number: '24711045.5'", after);
        Assert.Contains("Art Unit: '3658'", after);
        Assert.Equal(before.Split('\n').Length + 1, after.Split('\n').Length);
    }

    [Fact]
    public async Task Completion_sets_the_flag_and_history_reads_outcomes()
    {
        await _records.UpdateRecord(RecordSchema.WorkProduct, "Office Action- ACME-100-A",
            new Dictionary<string, object?> { ["Filed"] = "yes" }, null, WriteOptions.Default, "complete_work_product");
        Assert.Contains("Filed: true", _tv.Read("Records/Work Product/Office Action- ACME-100-A.md"));

        var context = new ContextService(_records, _docket);
        var ctx = JsonSerializer.SerializeToElement(context.MatterContext("ACME-100-A", 10));
        var history = ctx.GetProperty("history").EnumerateArray().ToList();
        Assert.Contains(history, h => h.GetProperty("summary").TryGetProperty("Outcome", out _));
        Assert.Contains(history, h => h.GetProperty("summary").TryGetProperty("Analysis", out var a) && a.GetString()!.Contains("teaching away"));
        Assert.Equal("Reference/Clients - Acme/Email Templates.md",
            ctx.GetProperty("client").GetProperty("reference_notes")[0].GetProperty("path").GetString());
    }

    [Fact]
    public void Frontmatter_writer_quotes_ambiguous_strings()
    {
        Assert.Equal("'true'", FrontmatterWriter.Scalar("true", false));
        Assert.Equal("'3658'", FrontmatterWriter.Scalar("3658", false));
        Assert.Equal("'2026-03-26'", FrontmatterWriter.Scalar("2026-03-26", false));
        Assert.Equal("'[[Records/Matters/X]]'", FrontmatterWriter.Scalar("[[Records/Matters/X]]", false));
        Assert.Equal("' CTRE'", FrontmatterWriter.Scalar(" CTRE", false));
        Assert.Equal("'Office Action: X'", FrontmatterWriter.Scalar("Office Action: X", false));
        Assert.Equal("Office Action", FrontmatterWriter.Scalar("Office Action", false));
        Assert.Equal("File By Date", FrontmatterWriter.Scalar("File By Date", isKey: true));
        Assert.Equal("'Key: with colon'", FrontmatterWriter.Scalar("Key: with colon", isKey: true));
    }
}
