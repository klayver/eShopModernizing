using System.Net;
using AngleSharp.Html.Dom;

namespace eShopLegacyMVC.CharacterizationTests;

/// <summary>
/// Characterization tests for the catalog use cases, recorded against the legacy application
/// with its seeded data (12 items). They exercise the running web app over HTTP only, so the
/// same tests apply to any host of the catalog UI.
///
/// All tests live in one class so xUnit runs them sequentially; tests that change data
/// create their own item and remove it again.
/// </summary>
public sealed class CatalogCharacterizationTests : IDisposable
{
    private const int SeededItemCount = 12;

    private readonly CatalogClient client = new();

    public void Dispose() => client.Dispose();

    // ---------- List with paging ----------

    [Fact]
    public async Task Root_ShowsCatalogIndex()
    {
        var page = await client.GetPageAsync("");

        Assert.Equal(10, CatalogClient.CatalogRows(page).Count);
        Assert.Equal($"Showing 10 of {SeededItemCount} products - Page 1 - 2", PagerText(page));
    }

    [Fact]
    public async Task Index_DefaultPage_ShowsFirstTenItemsOrderedById()
    {
        var page = await client.GetPageAsync("Catalog/Index");

        var ids = CatalogClient.CatalogRows(page).Select(RowId).ToList();
        Assert.Equal(10, ids.Count);
        Assert.Equal(ids.OrderBy(i => i).ToList(), ids);
        Assert.Equal(1, ids[0]);
        Assert.Equal($"Showing 10 of {SeededItemCount} products - Page 1 - 2", PagerText(page));
    }

    [Fact]
    public async Task Index_FirstRow_ShowsAllColumns()
    {
        var page = await client.GetPageAsync("Catalog/Index");
        var row = CatalogClient.CatalogRows(page)[0];

        Assert.Equal(".NET Bot Black Hoodie", CatalogClient.Cell(row, 1));
        Assert.Equal(".NET Bot Black Hoodie", CatalogClient.Cell(row, 2));
        Assert.Equal(".NET", CatalogClient.Cell(row, 3));
        Assert.Equal("T-Shirt", CatalogClient.Cell(row, 4));
        Assert.Equal("1.png", CatalogClient.Cell(row, 6));
        Assert.Equal("100", CatalogClient.Cell(row, 7));
        Assert.Equal("0", CatalogClient.Cell(row, 8));
        Assert.Equal("0", CatalogClient.Cell(row, 9));

        var links = row.QuerySelectorAll("a").Select(a => a.TextContent.Trim()).ToList();
        Assert.Equal(new[] { "Edit", "Details", "Delete" }, links);
    }

    [Fact]
    public async Task Index_PriceIsRenderedAsUsDollarCurrency()
    {
        var page = await client.GetPageAsync("Catalog/Index");
        var row = CatalogClient.CatalogRows(page)[0];

        Assert.Equal("$19.50", CatalogClient.Cell(row, 5));
    }

    [Fact]
    public async Task Index_ThumbnailPointsToPictureEndpointThatServesPng()
    {
        var page = await client.GetPageAsync("Catalog/Index");
        var img = CatalogClient.CatalogRows(page)[0].QuerySelector("img.esh-thumbnail")!;
        var src = img.GetAttribute("src")!;

        Assert.EndsWith("/items/1/pic", src);

        var response = await client.GetAsync(new Uri(src).PathAndQuery.TrimStart('/'));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Index_LastPage_ShowsRemainingItems_AndPagerQuirk()
    {
        var page = await client.GetPageAsync("Catalog/Index?pageSize=5&pageIndex=2");

        var ids = CatalogClient.CatalogRows(page).Select(RowId).ToList();
        Assert.Equal(new[] { 11, 12 }, ids);
        // Legacy behavior: "Showing" displays the page size, not the number of rows on the page.
        Assert.Equal($"Showing 5 of {SeededItemCount} products - Page 3 - 3", PagerText(page));
        Assert.False(IsPagerLinkHidden(page, "Previous"));
        Assert.True(IsPagerLinkHidden(page, "Next"));
    }

    [Fact]
    public async Task Index_FirstPage_HidesPrevious_ShowsNext()
    {
        var page = await client.GetPageAsync("Catalog/Index?pageSize=5&pageIndex=0");

        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, CatalogClient.CatalogRows(page).Select(RowId).ToList());
        Assert.True(IsPagerLinkHidden(page, "Previous"));
        Assert.False(IsPagerLinkHidden(page, "Next"));

        var next = PagerLink(page, "Next").GetAttribute("href")!;
        Assert.Contains("pageSize=5", next);
        Assert.Contains("pageIndex=1", next);
    }

    // ---------- Details ----------

    [Fact]
    public async Task Details_ExistingItem_ShowsAllFields()
    {
        var page = await client.GetPageAsync("Catalog/Details/1");
        var fields = CatalogClient.DefinitionList(page);

        Assert.Equal(".NET Bot Black Hoodie", fields["Name"]);
        Assert.Equal(".NET Bot Black Hoodie", fields["Description"]);
        Assert.Equal(".NET", fields["Brand"]);
        Assert.Equal("T-Shirt", fields["Type"]);
        Assert.Equal("$19.50", fields["Price"]);
        Assert.Equal("1.png", fields["Picture name"]);
        Assert.Equal("100", fields["Stock"]);
        Assert.Equal("0", fields["Restock"]);
        Assert.Equal("0", fields["Max stock"]);
        Assert.EndsWith("/items/1/pic", page.QuerySelector("img.esh-picture")!.GetAttribute("src"));
    }

    [Fact]
    public async Task Details_WithoutId_ReturnsBadRequest()
    {
        var response = await client.GetAsync("Catalog/Details");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("Catalog/Details/9999")]
    [InlineData("Catalog/Edit/9999")]
    [InlineData("Catalog/Delete/9999")]
    public async Task UnknownItem_ReturnsNotFound(string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    // ---------- Create ----------

    [Fact]
    public async Task CreateForm_OffersBrandsAndTypes()
    {
        var page = await client.GetPageAsync("Catalog/Create");
        var form = page.Forms.First(f => string.Equals(f.Method, "post", StringComparison.OrdinalIgnoreCase));

        Assert.Equal(new[] { "Azure", ".NET", "Visual Studio", "SQL Server", "Other" }, Options(form, "CatalogBrandId"));
        Assert.Equal(new[] { "Mug", "T-Shirt", "Sheet", "USB Memory Stick" }, Options(form, "CatalogTypeId"));
    }

    [Fact]
    public async Task Create_ValidItem_RedirectsToIndex_AndItemIsListed()
    {
        var name = UniqueName("create");
        try
        {
            var response = await client.SubmitFormAsync("Catalog/Create", new Dictionary<string, string>
            {
                ["Name"] = name,
                ["Description"] = "Characterization create",
                ["Price"] = "12",
                ["CatalogBrandId"] = "2",
                ["CatalogTypeId"] = "1",
                ["AvailableStock"] = "7",
                ["RestockThreshold"] = "1",
                ["MaxStockThreshold"] = "20",
            });

            await AssertRedirectsToIndexAsync(response);

            var id = await client.FindItemIdByNameAsync(name);
            Assert.NotNull(id);

            var fields = CatalogClient.DefinitionList(await client.GetPageAsync($"Catalog/Details/{id}"));
            Assert.Equal("Characterization create", fields["Description"]);
            Assert.Equal(".NET", fields["Brand"]);
            Assert.Equal("Mug", fields["Type"]);
            Assert.Equal("$12.00", fields["Price"]);
            Assert.Equal("dummy.png", fields["Picture name"]);
            Assert.Equal("7", fields["Stock"]);
            Assert.Equal("1", fields["Restock"]);
            Assert.Equal("20", fields["Max stock"]);

            var index = await client.GetPageAsync("Catalog/Index");
            Assert.Equal($"Showing 10 of {SeededItemCount + 1} products - Page 1 - 2", PagerText(index));
        }
        finally
        {
            await DeleteIfExistsAsync(name);
        }
    }

    [Fact]
    public async Task Create_WithoutName_ShowsFormAgain_AndCreatesNothing()
    {
        var response = await client.SubmitFormAsync("Catalog/Create", new Dictionary<string, string>
        {
            ["Name"] = "",
            ["Price"] = "5",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("The Name field is required.", html);

        var index = await client.GetPageAsync("Catalog/Index");
        Assert.Equal($"Showing 10 of {SeededItemCount} products - Page 1 - 2", PagerText(index));
    }

    [Fact]
    public async Task Create_WithoutAntiForgeryToken_IsRejected()
    {
        var name = UniqueName("csrf");
        try
        {
            var response = await client.SubmitFormAsync("Catalog/Create", new Dictionary<string, string>
            {
                ["Name"] = name,
                ["__RequestVerificationToken"] = "",
            });

            Assert.False(response.IsSuccessStatusCode);
            Assert.NotEqual(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Null(await client.FindItemIdByNameAsync(name));
        }
        finally
        {
            await DeleteIfExistsAsync(name);
        }
    }

    // ---------- Edit ----------

    [Fact]
    public async Task Edit_ChangesArePersisted_AndRedirectToIndex()
    {
        var name = UniqueName("edit");
        var renamed = name + "-renamed";
        try
        {
            var id = await CreateItemAsync(name);

            var editPage = await client.GetPageAsync($"Catalog/Edit/{id}");
            var form = editPage.Forms.First(f => string.Equals(f.Method, "post", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(name, ((IHtmlInputElement)form.Elements["Name"]!).Value);

            var response = await client.SubmitFormAsync($"Catalog/Edit/{id}", new Dictionary<string, string>
            {
                ["Name"] = renamed,
                ["Price"] = "33.5",
                ["AvailableStock"] = "42",
            });

            await AssertRedirectsToIndexAsync(response);

            var fields = CatalogClient.DefinitionList(await client.GetPageAsync($"Catalog/Details/{id}"));
            Assert.Equal(renamed, fields["Name"]);
            Assert.Equal("$33.50", fields["Price"]);
            Assert.Equal("42", fields["Stock"]);
            Assert.Equal("Characterization item", fields["Description"]);
        }
        finally
        {
            await DeleteIfExistsAsync(renamed);
            await DeleteIfExistsAsync(name);
        }
    }

    [Fact]
    public async Task Edit_WithoutName_ShowsFormAgain_AndKeepsItem()
    {
        var name = UniqueName("edit-invalid");
        try
        {
            var id = await CreateItemAsync(name);

            var response = await client.SubmitFormAsync($"Catalog/Edit/{id}", new Dictionary<string, string> { ["Name"] = "" });

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("The Name field is required.", await response.Content.ReadAsStringAsync());
            Assert.Equal(name, CatalogClient.DefinitionList(await client.GetPageAsync($"Catalog/Details/{id}"))["Name"]);
        }
        finally
        {
            await DeleteIfExistsAsync(name);
        }
    }

    // ---------- Delete ----------

    [Fact]
    public async Task Delete_ConfirmationPage_ShowsItem()
    {
        var page = await client.GetPageAsync("Catalog/Delete/1");

        Assert.Contains("Are you sure you want to delete this?", page.Body!.TextContent);
        Assert.Equal(".NET Bot Black Hoodie", CatalogClient.DefinitionList(page)["Name"]);
    }

    [Fact]
    public async Task Delete_Confirmed_RemovesItem_AndRedirectsToIndex()
    {
        var name = UniqueName("delete");
        try
        {
            var id = await CreateItemAsync(name);

            var response = await client.SubmitFormAsync($"Catalog/Delete/{id}");

            await AssertRedirectsToIndexAsync(response);
            Assert.Null(await client.FindItemIdByNameAsync(name));
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"Catalog/Details/{id}")).StatusCode);
        }
        finally
        {
            await DeleteIfExistsAsync(name);
        }
    }

    // ---------- Helpers ----------

    private static string UniqueName(string prefix) => $"ct-{prefix}-{Guid.NewGuid():N}"[..30];

    private async Task<int> CreateItemAsync(string name)
    {
        var response = await client.SubmitFormAsync("Catalog/Create", new Dictionary<string, string>
        {
            ["Name"] = name,
            ["Description"] = "Characterization item",
            ["Price"] = "10",
            ["AvailableStock"] = "3",
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return await client.FindItemIdByNameAsync(name) ?? throw new InvalidOperationException($"Item {name} was not created.");
    }

    private async Task DeleteIfExistsAsync(string name)
    {
        var id = await client.FindItemIdByNameAsync(name);
        if (id != null) await client.SubmitFormAsync($"Catalog/Delete/{id}");
    }

    private async Task AssertRedirectsToIndexAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!;
        var path = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;

        var index = await client.GetPageAsync(path.TrimStart('/'));
        Assert.StartsWith("Showing 10 of", PagerText(index));
    }

    private static int RowId(AngleSharp.Dom.IElement row)
    {
        var href = row.QuerySelectorAll("a").First(a => a.TextContent.Trim() == "Details").GetAttribute("href")!;
        return int.Parse(href.TrimEnd('/').Split('/').Last());
    }

    private static string PagerText(IHtmlDocument page) =>
        string.Join(" ", page.QuerySelector("span.esh-pager-item")!.TextContent
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static AngleSharp.Dom.IElement PagerLink(IHtmlDocument page, string text) =>
        page.QuerySelectorAll(".esh-pager a").First(a => a.TextContent.Trim() == text);

    private static bool IsPagerLinkHidden(IHtmlDocument page, string text) =>
        PagerLink(page, text).ClassList.Contains("esh-pager-item--hidden");

    private static string[] Options(IHtmlFormElement form, string selectName) =>
        ((IHtmlSelectElement)form.Elements[selectName]!).Options.Select(o => o.Text.Trim()).ToArray();
}
