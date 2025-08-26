using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Linq;
using System.Globalization;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using HtmlAgilityPack;
using CsvHelper;
using ExcelDataReader;

class Program
{
    static HttpClient http = new HttpClient();
    static string baseDomain = "https://gis.vgsi.com";

    static async Task Main()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var urls = LoadUrls("VGSIScraper/urls.txt");

        Console.Write("Enter the town you want to scrape: ");
        var desiredTown = Console.ReadLine()?.Trim().ToLowerInvariant();

        foreach (var baseUrl in urls)
        {
            var town = baseUrl.TrimEnd('/').Split('/').Last().Replace("ct", "", StringComparison.OrdinalIgnoreCase);
            if (!town.Equals(desiredTown, StringComparison.OrdinalIgnoreCase))
                continue;
            var csvFile = $"VGSIScraper/{town}_Properties.csv";
            if (File.Exists(csvFile))
            {
                Console.WriteLine($"⏩ Skipping {town}, CSV already exists.");
                continue;
            }

            Console.WriteLine($"\n📍 Processing {town}...");
            try
            {
                var streetLinks = await GetAllStreetLinks(baseUrl);
                Console.WriteLine($"Found {streetLinks.Count} streets for {town}.");
                var parcelLinksPerStreet = new List<List<string>>();
                var scrapingTasks = new List<Task>();
                var allFields = new HashSet<string>();
                var rows = new List<Dictionary<string, string>>();
                int totalParcels = 0;
                int parcelsScraped = 0;

                // Count total parcels before starting the scraping process
                Console.WriteLine("Counting total parcels. This may take a while...");
                totalParcels = 0;
                foreach (var street in streetLinks)
                {
                    var parcelLinks = await GetParcelLinks(baseUrl + street);
                    totalParcels += parcelLinks.Count;
                    Console.SetCursorPosition(0, Console.CursorTop); // Move cursor to the start of the line
                    Console.Write($"Counting parcels: {totalParcels} found so far...");
                }

                Console.WriteLine($"\nTotal parcels to scrape: {totalParcels}");

                // Reset progress bar and start scraping
                parcelsScraped = 0;
                foreach (var street in streetLinks)
                {
                    var parcelLinks = await GetParcelLinks(baseUrl + street);
                    foreach (var parcel in parcelLinks) // Removed the .Take(300) limiter
                    {
                        var row = await ScrapeParcelAsDict(baseUrl + parcel);
                        if (row != null)
                        {
                            lock (rows)
                            {
                                foreach (var key in row.Keys)
                                    allFields.Add(key);
                                rows.Add(row);
                            }
                        }

                        // Update progress
                        lock (rows) parcelsScraped++;
                        Console.SetCursorPosition(0, Console.CursorTop); // Move cursor to the start of the line
                        DrawProgressBar(parcelsScraped, totalParcels, "Scraping parcels: ");
                    }
                }

                Console.WriteLine();
                Console.WriteLine($"✅ Finished scraping {parcelsScraped}/{totalParcels} parcels.");

                using (var writer = new StreamWriter(csvFile))
                using (var csv = new CsvWriter(writer, CultureInfo.InvariantCulture))
                {
                    foreach (var field in allFields)
                        csv.WriteField(field);
                    csv.NextRecord();

                    foreach (var row in rows)
                    {
                        foreach (var field in allFields)
                        {
                            var value = row.ContainsKey(field) ? row[field] : null;
                            csv.WriteField(string.IsNullOrWhiteSpace(value) || value == "&nbsp;" ? "" : value);
                        }
                        csv.NextRecord();
                    }
                }

                Console.WriteLine($"✅ Finished {town}, saved {rows.Count} properties.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ Failed for {town}: {ex.Message}");
            }
        }
    }

    static List<string> LoadUrls(string path) =>
        File.ReadAllLines(path).Where(line => !string.IsNullOrWhiteSpace(line)).ToList();

    static async Task<string> GetHtmlWithRetries(string url, int maxRetries = 3, int delayMilliseconds = 1000)
    {
        for (int attempt = 1; attempt <= maxRetries; attempt++)
        {
            try
            {
                return await http.GetStringAsync(url);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ Attempt {attempt} failed for {url}: {ex.Message}");
                if (attempt == maxRetries)
                    throw;
                await Task.Delay(delayMilliseconds);
            }
        }
        throw new Exception("Unreachable code"); // This should never be hit
    }

    static async Task<List<string>> GetStreetLinks(string url)
    {
        var result = new List<string>();
        var html = await GetHtmlWithRetries(url);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var links = doc.DocumentNode.SelectNodes("//a[starts-with(@href, 'Streets.aspx?Name=')]");
        if (links != null) result.AddRange(links.Select(l => l.GetAttributeValue("href", "")));
        return result;
    }

    static async Task<List<string>> GetParcelLinks(string streetUrl)
    {
        var result = new List<string>();
        var html = await GetHtmlWithRetries(streetUrl);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var links = doc.DocumentNode.SelectNodes("//a[contains(@href, 'Parcel.aspx?pid=')]");
        if (links != null) result.AddRange(links.Select(l => l.GetAttributeValue("href", "")));
        return result;
    }

    static async Task<List<string>> GetStreetPaginationLinks(string url)
    {
        var result = new List<string>();
        var html = await GetHtmlWithRetries(url);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        var links = doc.DocumentNode.SelectNodes("//fieldset[contains(@class, 'search')]//div//a");
        if (links != null) result.AddRange(links.Select(l => l.GetAttributeValue("href", "")));
        return result;
    }

    static async Task<List<string>> GetAllStreetLinks(string baseUrl)
    {
        var allStreetLinks = new List<string>();
        var paginationLinks = await GetStreetPaginationLinks(baseUrl + "Streets.aspx");
        paginationLinks.Insert(0, "Streets.aspx");
        var seen = new HashSet<string>();
        foreach (var page in paginationLinks.Distinct())
        {
            var streetLinks = await GetStreetLinks(baseUrl + page);
            foreach (var s in streetLinks)
                if (seen.Add(s)) allStreetLinks.Add(s);
        }
        return allStreetLinks;
    }

    static async Task<Dictionary<string, string>?> ScrapeParcelAsDict(string url)
    {
        var html = await GetHtmlWithRetries(url);
        var doc = new HtmlDocument();
        doc.LoadHtml(html);
        try
        {
            var data = new Dictionary<string, string>();

            // Extract data from <dl> elements
            var dlElements = doc.DocumentNode.SelectNodes("//dl");
            if (dlElements != null)
            {
                foreach (var dl in dlElements)
                {
                    var dtElements = dl.SelectNodes(".//dt");
                    var ddElements = dl.SelectNodes(".//dd");
                    if (dtElements != null && ddElements != null && dtElements.Count == ddElements.Count)
                    {
                        for (int i = 0; i < dtElements.Count; i++)
                        {
                            var label = dtElements[i].InnerText.Trim().TrimEnd(':');
                            var value = ddElements[i].InnerText.Trim();
                            if (!string.IsNullOrWhiteSpace(value) && value != "&nbsp;")
                            {
                                data[label] = value;
                            }
                        }
                    }
                }
            }

            // Extract data from <table> elements
            var tableRows = doc.DocumentNode.SelectNodes("//table//tr");
            if (tableRows != null)
            {
                foreach (var row in tableRows)
                {
                    var cells = row.SelectNodes(".//td");
                    if (cells != null && cells.Count == 2)
                    {
                        var label = cells[0].InnerText.Trim().TrimEnd(':');
                        var value = cells[1].InnerText.Trim();
                        if (!string.IsNullOrWhiteSpace(value) && value != "&nbsp;")
                        {
                            data[label] = value;
                        }
                    }
                }
            }

            // Ensure all fields are assigned an empty string if null or invalid
            foreach (var key in data.Keys.ToList())
            {
                if (string.IsNullOrWhiteSpace(data[key]) || data[key] == "&nbsp;")
                {
                    data[key] = "";
                }
            }

            return data;
        }
        catch
        {
            Console.WriteLine($"❌ Failed to scrape {url}");
            return null;
        }
    }

    static void DrawProgressBar(int progress, int total, string prefix = "")
    {
        int barSize = 40;
        double percent = total > 0 ? (double)progress / total : 0;
        int chars = (int)(percent * barSize);
        string bar = new string('#', chars) + new string('-', barSize - chars);
        Console.Write($"\r{prefix}[{bar}] {progress}/{total} ({percent:P0})   ");
        Console.Out.Flush(); // Ensure progress bar is visible immediately
        if (progress == total) Console.WriteLine();
    }
}
