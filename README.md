# PropScrape

PropScrape is a .NET console application built as a freelance project to automate the extraction of property record data from publicly available VGSI GIS assessor sites.  
It crawls town property pages, gathers parcel-level details, and exports the results into clean, structured CSV files for analysis.

---

## Features
- Automatically discovers all streets and parcels for a given town  
- Progress tracking with a dynamic progress bar and retry logic  
- Extracts data from both `<dl>` and `<table>` elements for maximum coverage  
- Uses HtmlAgilityPack for robust HTML parsing  
- Exports results to CSV (via CsvHelper) with standardized headers  
- Includes an example output file: `monroe_Properties.csv`

---

## Tech Stack
- C# / .NET  
- HttpClient for web requests  
- HtmlAgilityPack for HTML parsing  
- CsvHelper for CSV export  

---

## Usage
1. Clone the repository.  
2. Add desired town URLs to `urls.txt` (sample list provided).  
3. Run the program and enter the town you want to scrape when prompted.  
4. The CSV file will be created in the project directory.

Note: Run time varies depending on the size of the town. Larger towns with many parcels (for example, Bridgeport or Stamford) will take significantly longer to process compared to smaller towns.

---

Example:  
```bash
dotnet run --project VGSIScraper
