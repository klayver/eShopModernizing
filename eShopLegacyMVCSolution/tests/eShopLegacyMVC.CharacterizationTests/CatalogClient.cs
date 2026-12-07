using System.Net;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace eShopLegacyMVC.CharacterizationTests;

/// <summary>
/// Black-box HTTP client for the catalog web UI.
/// The base URL comes from the environment variable ESHOP_BASE_URL (default: http://localhost:52429/).
/// </summary>
public sealed class CatalogClient : IDisposable
{
    private readonly HttpClient http;
    private readonly HtmlParser parser = new();

    public CatalogClient()
    {
        var baseUrl = Environment.GetEnvironmentVariable("ESHOP_BASE_URL") ?? "http://localhost:52429/";
        if (!baseUrl.EndsWith('/')) baseUrl += "/";

        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false,
            CookieContainer = new CookieContainer(),
            UseCookies = true,
        };
        http = new HttpClient(handler) { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(60) };
    }

    public Task<HttpResponseMessage> GetAsync(string path) => http.GetAsync(path);

    public async Task<IHtmlDocument> GetPageAsync(string path)
    {
        var response = await http.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return parser.ParseDocument(await response.Content.ReadAsStringAsync());
    }

    /// <summary>
    /// Submits the first POST form on the page with all its current field values,
    /// after applying the given overrides.
    /// </summary>
    public async Task<HttpResponseMessage> SubmitFormAsync(string path, IDictionary<string, string>? overrides = null)
    {
        var page = await GetPageAsync(path);
        var form = page.Forms.First(f => string.Equals(f.Method, "post", StringComparison.OrdinalIgnoreCase));

        var fields = new List<KeyValuePair<string, string>>();
        foreach (var element in form.Elements)
        {
            switch (element)
            {
                case IHtmlInputElement input when !string.IsNullOrEmpty(input.Name):
                    if (input.Type is "submit" or "button" or "reset") break;
                    if (input.Type is "checkbox" or "radio" && !input.IsChecked) break;
                    fields.Add(new(input.Name!, input.Value));
                    break;
                case IHtmlSelectElement select when !string.IsNullOrEmpty(select.Name):
                    var selected = select.Options.FirstOrDefault(o => o.IsSelected) ?? select.Options.FirstOrDefault();
                    if (selected != null) fields.Add(new(select.Name!, selected.Value));
                    break;
                case IHtmlTextAreaElement area when !string.IsNullOrEmpty(area.Name):
                    fields.Add(new(area.Name!, area.Value));
                    break;
            }
        }

        if (overrides != null)
        {
            foreach (var (key, value) in overrides)
            {
                fields.RemoveAll(f => f.Key == key);
                fields.Add(new(key, value));
            }
        }

        var action = string.IsNullOrEmpty(form.GetAttribute("action")) ? path : form.GetAttribute("action")!;
        return await http.PostAsync(action, new FormUrlEncodedContent(fields));
    }

    /// <summary>Returns the id of the first catalog row whose name cell equals the given name, or null.</summary>
    public async Task<int?> FindItemIdByNameAsync(string name)
    {
        var page = await GetPageAsync("Catalog/Index?pageSize=1000&pageIndex=0");
        foreach (var row in CatalogRows(page))
        {
            if (Cell(row, 1) == name)
            {
                var edit = row.QuerySelectorAll("a").First(a => a.TextContent.Trim() == "Edit");
                return int.Parse(edit.GetAttribute("href")!.TrimEnd('/').Split('/').Last());
            }
        }
        return null;
    }

    public static IReadOnlyList<IElement> CatalogRows(IHtmlDocument page) =>
        page.QuerySelectorAll("table.table tbody tr").ToList();

    public static string Cell(IElement row, int index) =>
        row.QuerySelectorAll("td")[index].TextContent.Trim();

    /// <summary>Reads a details/delete page into a label → value map (dt/dd pairs).</summary>
    public static Dictionary<string, string> DefinitionList(IHtmlDocument page)
    {
        var result = new Dictionary<string, string>();
        var terms = page.QuerySelectorAll("dl dt").ToList();
        var values = page.QuerySelectorAll("dl dd").ToList();
        for (var i = 0; i < Math.Min(terms.Count, values.Count); i++)
        {
            var key = terms[i].TextContent.Trim();
            if (key.Length > 0) result[key] = values[i].TextContent.Trim();
        }
        return result;
    }

    public void Dispose() => http.Dispose();
}
