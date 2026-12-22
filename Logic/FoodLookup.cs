using CarCareTracker.Models;
using System.Text.Json.Nodes;

namespace CarCareTracker.Logic
{
    /// <summary>A product name found online for a label that is in neither Vietnamese nor English.</summary>
    public record FoodOnlineName(string Name, string Url);

    public interface IFoodLookup
    {
        /// <summary>Looks the product up on Open Food Facts; null when it is off, not found or the site does not answer.</summary>
        Task<FoodOnlineName?> Find(FoodLabelReading reading);
    }

    /// <summary>
    /// Finds a product's Vietnamese or English name on Open Food Facts, the open food database. Only the barcode,
    /// or the printed name and brand, leave the server: never the photo, the user or any health data.
    /// Turned off with LUBELOGGER_FOOD_ONLINE_LOOKUP=false.
    /// </summary>
    public class FoodLookup : IFoodLookup
    {
        public const string BaseUrl = "https://world.openfoodfacts.org";
        private const string Fields = "code,product_name,product_name_vi,product_name_en,brands";
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<FoodLookup> _logger;
        private readonly bool _enabled;
        public FoodLookup(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<FoodLookup> logger)
        {
            _httpClientFactory = httpClientFactory;
            _logger = logger;
            _enabled = !string.Equals(configuration["LUBELOGGER_FOOD_ONLINE_LOOKUP"], "false", StringComparison.OrdinalIgnoreCase);
        }

        public static string ProductUrl(string code) => $"{BaseUrl}/product/{Uri.EscapeDataString(code)}";

        private static string Text(JsonNode? node, string name) => node?[name]?.GetValueKind() == System.Text.Json.JsonValueKind.String ? (node[name]!.GetValue<string>() ?? string.Empty).Trim() : string.Empty;

        /// <summary>The best name of one product: Vietnamese, then English, then as entered, with the brand.</summary>
        public static FoodOnlineName? NameOf(JsonNode? product)
        {
            if (product == null)
            {
                return null;
            }
            var code = new string(Text(product, "code").Where(char.IsDigit).ToArray());
            var name = new[] { Text(product, "product_name_vi"), Text(product, "product_name_en"), Text(product, "product_name") }.FirstOrDefault(x => x.Length > 0) ?? string.Empty;
            if (name.Length == 0 || code.Length == 0)
            {
                return null;
            }
            var brand = Text(product, "brands").Split(',').Select(x => x.Trim()).FirstOrDefault(x => x.Length > 0) ?? string.Empty;
            if (brand.Length > 0 && !name.Contains(brand, StringComparison.OrdinalIgnoreCase))
            {
                name = $"{name} ({brand})";
            }
            return new FoodOnlineName(name.Length > 160 ? name.Substring(0, 160) : name, ProductUrl(code));
        }

        /// <summary>Parses /api/v2/product/{code}.</summary>
        public static FoodOnlineName? ParseProduct(string json)
        {
            try
            {
                var root = JsonNode.Parse(json);
                return root?["status"]?.GetValue<int>() == 1 ? NameOf(root["product"]) : null;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Parses a name search, keeping a hit only when its brand or name matches what the label says: a search by
        /// name alone often returns a different product, and a wrong name is worse than none.
        /// </summary>
        public static FoodOnlineName? ParseSearch(string json, FoodLabelReading reading)
        {
            try
            {
                var products = JsonNode.Parse(json)?["products"]?.AsArray();
                if (products == null)
                {
                    return null;
                }
                foreach (var product in products)
                {
                    var brands = Text(product, "brands");
                    var name = Text(product, "product_name");
                    bool brandMatches = reading.Brand.Length > 1 && brands.Split(',').Any(x => x.Trim().Length > 1 && (x.Trim().Contains(reading.Brand, StringComparison.OrdinalIgnoreCase) || reading.Brand.Contains(x.Trim(), StringComparison.OrdinalIgnoreCase)));
                    bool nameMatches = reading.ProductName.Length > 1 && string.Equals(name, reading.ProductName, StringComparison.OrdinalIgnoreCase);
                    if (brandMatches || nameMatches)
                    {
                        var found = NameOf(product);
                        if (found != null)
                        {
                            return found;
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
            return null;
        }

        public async Task<FoodOnlineName?> Find(FoodLabelReading reading)
        {
            if (!_enabled)
            {
                return null;
            }
            try
            {
                var client = _httpClientFactory.CreateClient();
                client.Timeout = TimeSpan.FromSeconds(8);
                //Open Food Facts asks every app to name itself.
                client.DefaultRequestHeaders.UserAgent.ParseAdd("SoiThoFamilyFinance/1.0");
                if (reading.Barcode.Length >= 8)
                {
                    var response = await client.GetAsync($"{BaseUrl}/api/v2/product/{Uri.EscapeDataString(reading.Barcode)}?fields={Fields}");
                    if (response.IsSuccessStatusCode)
                    {
                        var found = ParseProduct(await response.Content.ReadAsStringAsync());
                        if (found != null)
                        {
                            return found;
                        }
                    }
                }
                var terms = $"{reading.Brand} {reading.ProductName}".Trim();
                if (terms.Length < 3)
                {
                    return null;
                }
                var search = await client.GetAsync($"{BaseUrl}/cgi/search.pl?search_terms={Uri.EscapeDataString(terms)}&search_simple=1&action=process&json=1&page_size=5&fields={Fields}");
                return search.IsSuccessStatusCode ? ParseSearch(await search.Content.ReadAsStringAsync(), reading) : null;
            }
            catch (Exception ex)
            {
                _logger.LogWarning("Open Food Facts lookup failed: {Message}", ex.Message);
                return null;
            }
        }
    }
}
