using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Infrastructure.Services;

/// <summary>
/// Extracts structured supplier, header, and line-item data from digital purchase invoice PDFs
/// and matches extracted rows against tenant Supplier and Item masters with candidate suggestions.
/// </summary>
public sealed class PdfPurchaseParserService : IPdfPurchaseParserService
{
    private static readonly Regex GstinRegex = new(
        @"\b\d{2}[A-Z]{5}\d{4}[A-Z][1-9A-Z]Z[0-9A-Z]\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex InvoiceNoRegex = new(
        @"(?:tax\s+invoice|invoice|inv|bill|voucher|doc(?:ument)?)\s*(?:no\.?|number|#|id)\s*[:\-]?\s*([A-Z0-9][A-Z0-9\/\-_]{1,32})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex DateLabelRegex = new(
        @"(?:invoice\s+date|bill\s+date|dated?|dt\.?)\s*[:\-]?\s*(\d{1,2}[\/\-\.]\d{1,2}[\/\-\.]\d{2,4}|\d{4}[\/\-]\d{1,2}[\/\-]\d{1,2}|\d{1,2}[\s\-][A-Za-z]{3,9}[\s\-]\d{2,4})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex AnyDateRegex = new(
        @"\b(\d{1,2}[\/\-\.]\d{1,2}[\/\-\.]\d{2,4}|\d{4}[\/\-]\d{1,2}[\/\-]\d{1,2}|\d{1,2}[\s\-][A-Za-z]{3,9}[\s\-]\d{2,4})\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex BarcodeHintRegex = new(
        @"\b(?:890\d{7,11}|\d{8}|\d{12,14}|[A-Z]{2,5}\d{4,10})\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex BatchHintRegex = new(
        @"(?:batch(?:\s*no)?|lot(?:\s*no)?|b\.no\.?)\s*[:\-#]?\s*([A-Z0-9][A-Z0-9\/\-]{1,20})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex MrpHintRegex = new(
        @"\bmrp\s*[:\-]?\s*(?:rs\.?|inr|₹)?\s*(\d+(?:,\d{3})*(?:\.\d{1,2})?)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private readonly TenantDbContext _db;

    public PdfPurchaseParserService(TenantDbContext db)
    {
        _db = db;
    }

    public async Task<ParsedPurchasePdfResponse> ParsePurchasePdfAsync(Stream pdfStream, string fileName, CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        await pdfStream.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();

        if (bytes.Length < 8 || Encoding.ASCII.GetString(bytes, 0, Math.Min(16, bytes.Length)).IndexOf("%PDF", StringComparison.OrdinalIgnoreCase) < 0)
            throw new InvalidOperationException("Uploaded file is not a valid PDF document.");

        var extraction = PdfTextExtractor.Extract(bytes);
        var rawLines = extraction.Lines;

        var isScanned = rawLines.Count == 0;
        var warning = isScanned
            ? "No selectable text was found inside this PDF (it may be a scanned/image-only bill). Please verify or enter items manually."
            : null;

        // Load tenant Supplier + Item + Tax masters once for fast scoring
        var suppliers = await (
            from s in _db.Suppliers.AsNoTracking()
            join l in _db.Ledgers.AsNoTracking() on s.LedgerId equals l.Id into lj
            from l in lj.DefaultIfEmpty()
            where !s.IsDeleted && s.IsActive
            select new SupplierLookupRow(
                s.Id,
                s.Code,
                s.Name,
                l != null ? l.Gstin : null,
                l != null ? l.StateCode : "32")
        ).ToListAsync(ct);

        var branchGstins = await _db.Branches.AsNoTracking()
            .Where(b => !b.IsDeleted && b.Gstin != null)
            .Select(b => b.Gstin!.ToUpperInvariant())
            .ToListAsync(ct);

        var taxes = await _db.TaxMasters.AsNoTracking()
            .Where(t => !t.IsDeleted)
            .ToDictionaryAsync(t => t.Id, t => t.TotalRatePercent, ct);

        var itemsRaw = await _db.Items.AsNoTracking()
            .Where(i => !i.IsDeleted && i.IsActive)
            .Select(i => new
            {
                i.Id,
                i.Code,
                i.Name,
                i.Barcode,
                i.HsnCode,
                i.PurchaseRate,
                i.SalesRate,
                i.Mrp,
                i.TaxMasterId
            })
            .ToListAsync(ct);

        var items = itemsRaw.Select(i => new ItemLookupRow(
            i.Id,
            i.Code,
            i.Name,
            i.Barcode,
            i.HsnCode,
            i.PurchaseRate,
            i.SalesRate,
            i.Mrp,
            i.TaxMasterId.HasValue && taxes.TryGetValue(i.TaxMasterId.Value, out var gst) ? gst : 0m)).ToList();

        // 1. Parse header fields
        var headerInfo = ExtractHeaderInfo(rawLines, branchGstins, suppliers);

        // 2. Parse invoice line table & score item matches
        var parsedRows = ExtractTableRows(rawLines);
        var matchedLines = new List<ParsedPdfPurchaseLineDto>(parsedRows.Count);
        for (var idx = 0; idx < parsedRows.Count; idx++)
        {
            matchedLines.Add(ScoreAndBuildLine(idx + 1, parsedRows[idx], items));
        }

        if (!isScanned && matchedLines.Count == 0)
        {
            warning = "Text was extracted from the PDF, but standard tabular item rows could not be auto-detected. Expand 'Extracted PDF Text' below to inspect and enter lines.";
        }

        return new ParsedPurchasePdfResponse(
            fileName,
            extraction.PageCount,
            isScanned,
            warning,
            headerInfo.MatchedSupplierId,
            headerInfo.MatchedSupplierName,
            headerInfo.ExtractedSupplierName,
            headerInfo.ExtractedSupplierGstin,
            headerInfo.SupplierInvoiceNo,
            headerInfo.BillDate,
            headerInfo.IsInterstate,
            headerInfo.SubTotal,
            headerInfo.TaxTotal,
            headerInfo.GrandTotal,
            headerInfo.SupplierCandidates,
            matchedLines,
            rawLines);
    }

    private sealed record SupplierLookupRow(long Id, string Code, string Name, string? Gstin, string StateCode);

    private sealed record ItemLookupRow(
        long Id,
        string Code,
        string Name,
        string? Barcode,
        string? HsnCode,
        decimal PurchaseRate,
        decimal SalesRate,
        decimal Mrp,
        decimal GstPercent);

    private sealed record ExtractedHeaderInfo(
        long? MatchedSupplierId,
        string? MatchedSupplierName,
        string? ExtractedSupplierName,
        string? ExtractedSupplierGstin,
        string? SupplierInvoiceNo,
        DateOnly? BillDate,
        bool? IsInterstate,
        decimal? SubTotal,
        decimal? TaxTotal,
        decimal? GrandTotal,
        IReadOnlyList<ParsedPdfCandidateSupplierDto> SupplierCandidates);

    private static ExtractedHeaderInfo ExtractHeaderInfo(
        IReadOnlyList<string> rawLines,
        IReadOnlyList<string> ownBranchGstins,
        IReadOnlyList<SupplierLookupRow> suppliers)
    {
        var fullText = string.Join("\n", rawLines);

        // GSTIN extraction (ignore tenant's own branch GSTINs so supplier GSTIN wins)
        string? supplierGstin = null;
        foreach (Match m in GstinRegex.Matches(fullText))
        {
            var g = m.Value.ToUpperInvariant();
            if (!ownBranchGstins.Contains(g, StringComparer.OrdinalIgnoreCase))
            {
                supplierGstin = g;
                break;
            }
        }

        // Invoice number
        string? invoiceNo = null;
        foreach (var line in rawLines.Take(30))
        {
            var clean = line.Replace(" | ", "  ");
            var m = InvoiceNoRegex.Match(clean);
            if (m.Success)
            {
                var candidate = m.Groups[1].Value.Trim().TrimEnd(',', ';', '.');
                if (!candidate.Equals("DATE", StringComparison.OrdinalIgnoreCase) &&
                    !candidate.Equals("TAX", StringComparison.OrdinalIgnoreCase) &&
                    candidate.Any(char.IsDigit))
                {
                    invoiceNo = candidate;
                    break;
                }
            }
        }

        // Bill date
        DateOnly? billDate = null;
        foreach (var line in rawLines.Take(30))
        {
            var clean = line.Replace(" | ", "  ");
            var m = DateLabelRegex.Match(clean);
            if (m.Success && TryParseDate(m.Groups[1].Value, out var d))
            {
                billDate = d;
                break;
            }
        }
        if (!billDate.HasValue)
        {
            foreach (var line in rawLines.Take(25))
            {
                var clean = line.Replace(" | ", "  ");
                var m = AnyDateRegex.Match(clean);
                if (m.Success && TryParseDate(m.Groups[1].Value, out var d))
                {
                    billDate = d;
                    break;
                }
            }
        }

        // Extracted supplier name heuristic: look for top lines before "Buyer/Bill To/Invoice" or explicit "Supplier/From/Seller/M/s"
        string? extractedSupplierName = null;
        foreach (var line in rawLines.Take(15))
        {
            var clean = line.Replace(" | ", " ").Trim();
            if (clean.Length < 4) continue;
            var lower = clean.ToLowerInvariant();
            if (lower.Contains("tax invoice") || lower.Contains("purchase order") || lower.StartsWith("page ") ||
                lower.StartsWith("bill to") || lower.StartsWith("buyer") || lower.StartsWith("ship to"))
                continue;

            var prefixMatch = Regex.Match(clean, @"^(?:supplier|seller|from|vendor|m\/s\.?)\s*[:\-]?\s*(.+)$", RegexOptions.IgnoreCase);
            if (prefixMatch.Success)
            {
                extractedSupplierName = TrimHeaderNoise(prefixMatch.Groups[1].Value);
                break;
            }

            if (extractedSupplierName is null && !lower.Contains("gstin") && !Regex.IsMatch(clean, @"^[\d\W]+$"))
            {
                extractedSupplierName = TrimHeaderNoise(clean);
            }
        }

        // Totals extraction from bottom lines
        decimal? subTotal = null, taxTotal = null, grandTotal = null;
        foreach (var line in rawLines.Reverse().Take(25))
        {
            var clean = line.Replace(" | ", " ");
            if (grandTotal is null && Regex.IsMatch(clean, @"\b(?:grand\s+total|net\s+amount|net\s+payable|invoice\s+total|total\s+amount)\b", RegexOptions.IgnoreCase))
            {
                grandTotal = ExtractTrailingDecimal(clean);
            }
            else if (taxTotal is null && Regex.IsMatch(clean, @"\b(?:total\s+tax|total\s+gst|gst\s+amount|cgst|sgst|igst)\b", RegexOptions.IgnoreCase))
            {
                taxTotal = ExtractTrailingDecimal(clean);
            }
            else if (subTotal is null && Regex.IsMatch(clean, @"\b(?:taxable\s+value|taxable\s+amount|sub\s*total)\b", RegexOptions.IgnoreCase))
            {
                subTotal = ExtractTrailingDecimal(clean);
            }
        }

        var isInterstate = fullText.Contains("IGST", StringComparison.OrdinalIgnoreCase) &&
                           !fullText.Contains("CGST", StringComparison.OrdinalIgnoreCase);

        // Score suppliers
        var scoredSuppliers = new List<ParsedPdfCandidateSupplierDto>();
        foreach (var s in suppliers)
        {
            int score = 0;
            string reason = "";
            if (!string.IsNullOrWhiteSpace(supplierGstin) &&
                string.Equals(s.Gstin, supplierGstin, StringComparison.OrdinalIgnoreCase))
            {
                score = 100;
                reason = "Exact GSTIN Match";
            }
            else if (!string.IsNullOrWhiteSpace(extractedSupplierName))
            {
                score = ComputeNameSimilarity(extractedSupplierName, s.Name);
                if (score >= 40) reason = $"Name Similarity ({score}%)";
            }
            else if (fullText.Contains(s.Name, StringComparison.OrdinalIgnoreCase) && s.Name.Length >= 4)
            {
                score = 90;
                reason = "Name Found in Header";
            }

            if (score > 0)
            {
                scoredSuppliers.Add(new ParsedPdfCandidateSupplierDto(s.Id, s.Code, s.Name, s.Gstin, s.StateCode, score, reason));
            }
        }

        var topSuppliers = scoredSuppliers
            .OrderByDescending(x => x.Score)
            .ThenBy(x => x.Name)
            .Take(5)
            .ToList();

        var bestSupplier = topSuppliers.FirstOrDefault(x => x.Score >= 60);

        return new ExtractedHeaderInfo(
            bestSupplier?.Id,
            bestSupplier?.Name,
            extractedSupplierName,
            supplierGstin,
            invoiceNo,
            billDate,
            isInterstate,
            subTotal,
            taxTotal,
            grandTotal,
            topSuppliers);
    }

    private sealed record RawParsedRow(
        string RawLine,
        string Description,
        string? CodeHint,
        string? BarcodeHint,
        string? HsnCode,
        string? BatchNo,
        decimal Quantity,
        decimal FreeQuantity,
        decimal Rate,
        decimal DiscountPercent,
        decimal Mrp,
        decimal GstPercent,
        decimal LineAmount);

    private sealed class ColumnLayout
    {
        public bool HasHeader { get; init; }
        public int DescCol { get; init; } = -1;
        public int HsnCol { get; init; } = -1;
        public int BatchCol { get; init; } = -1;
        public int QtyCol { get; init; } = -1;
        public int FreeCol { get; init; } = -1;
        public int MrpCol { get; init; } = -1;
        public int RateCol { get; init; } = -1;
        public int DiscCol { get; init; } = -1;
        public int GstCol { get; init; } = -1;
        public int AmountCol { get; init; } = -1;
    }

    private static List<RawParsedRow> ExtractTableRows(IReadOnlyList<string> rawLines)
    {
        var rows = new List<RawParsedRow>();
        ColumnLayout? layout = null;
        int headerIndex = -1;

        for (var i = 0; i < rawLines.Count; i++)
        {
            var detected = TryDetectHeaderColumns(rawLines[i]);
            if (detected is not null)
            {
                layout = detected;
                headerIndex = i;
                break;
            }
        }

        var startIdx = headerIndex >= 0 ? headerIndex + 1 : 0;

        for (var i = startIdx; i < rawLines.Count; i++)
        {
            var raw = rawLines[i].Trim();
            if (string.IsNullOrWhiteSpace(raw)) continue;

            var lower = raw.Replace(" | ", " ").ToLowerInvariant();
            if (StopTableKeywords(lower) && rows.Count > 0)
                break;

            // Skip page headers/noise
            if (lower.StartsWith("page ") || lower.Contains("gstin:") || lower.Contains("authorised signatory"))
                continue;

            // Check if this is a continuation metadata line for the previous item (e.g. "Batch: B101 MRP: 150")
            if (rows.Count > 0 && IsContinuationMetaLine(raw))
            {
                var prev = rows[^1];
                var batchMatch = BatchHintRegex.Match(raw);
                var mrpMatch = MrpHintRegex.Match(raw);
                rows[^1] = prev with
                {
                    BatchNo = prev.BatchNo ?? (batchMatch.Success ? batchMatch.Groups[1].Value : null),
                    Mrp = prev.Mrp > 0m ? prev.Mrp : (mrpMatch.Success ? ParseDecimalSafe(mrpMatch.Groups[1].Value) : 0m)
                };
                continue;
            }

            RawParsedRow? parsed = null;
            if (layout is not null && raw.Contains(" | ", StringComparison.Ordinal))
            {
                parsed = TryParseDelimitedRow(raw, layout);
            }

            parsed ??= TryParseHeuristicLine(raw);
            if (parsed is not null)
            {
                rows.Add(parsed);
            }
        }

        return rows;
    }

    private static bool StopTableKeywords(string lower)
        => Regex.IsMatch(lower, @"\b(sub\s*total|taxable\s+value|grand\s+total|total\s+amount|amount\s+in\s+words|bank\s+details|terms\s*&\s*conditions|for\s+.*\b(pvt|llp|traders|enterprises)\b)\b");

    private static bool IsContinuationMetaLine(string line)
    {
        var clean = line.Replace(" | ", " ").Trim();
        return (BatchHintRegex.IsMatch(clean) || MrpHintRegex.IsMatch(clean)) &&
               !Regex.IsMatch(clean, @"^\d+\s+[A-Za-z]");
    }

    private static ColumnLayout? TryDetectHeaderColumns(string line)
    {
        var cols = line.Split(" | ", StringSplitOptions.TrimEntries);
        var lowerFull = line.ToLowerInvariant();
        var hasQtyOrRate = lowerFull.Contains("qty") || lowerFull.Contains("quantity") || lowerFull.Contains("rate") || lowerFull.Contains("price");
        var hasDesc = lowerFull.Contains("item") || lowerFull.Contains("particular") || lowerFull.Contains("description") || lowerFull.Contains("product") || lowerFull.Contains("goods");
        if (!hasQtyOrRate || !hasDesc) return null;

        if (cols.Length < 3)
        {
            return new ColumnLayout { HasHeader = true };
        }

        int desc = -1, hsn = -1, batch = -1, qty = -1, free = -1, mrp = -1, rate = -1, disc = -1, gst = -1, amount = -1;
        for (var idx = 0; idx < cols.Length; idx++)
        {
            var c = cols[idx].ToLowerInvariant();
            if (desc < 0 && (c.Contains("item") || c.Contains("particular") || c.Contains("description") || c.Contains("product") || c.Contains("goods")))
                desc = idx;
            else if (hsn < 0 && (c.Contains("hsn") || c.Contains("sac")))
                hsn = idx;
            else if (batch < 0 && (c.Contains("batch") || c.Contains("lot")))
                batch = idx;
            else if (free < 0 && c.Contains("free"))
                free = idx;
            else if (qty < 0 && (c.Contains("qty") || c.Contains("quantity") || c == "qnty"))
                qty = idx;
            else if (mrp < 0 && c.Contains("mrp"))
                mrp = idx;
            else if (rate < 0 && (c.Contains("rate") || c.Contains("price") || c.Contains("unit cost")))
                rate = idx;
            else if (disc < 0 && (c.Contains("disc") || c.Contains("dis%")))
                disc = idx;
            else if (gst < 0 && (c.Contains("gst") || c.Contains("tax")))
                gst = idx;
            else if (c.Contains("amount") || c.Contains("total") || c.Contains("net") || c.Contains("value"))
                amount = idx;
        }

        return new ColumnLayout
        {
            HasHeader = true,
            DescCol = desc,
            HsnCol = hsn,
            BatchCol = batch,
            QtyCol = qty,
            FreeCol = free,
            MrpCol = mrp,
            RateCol = rate,
            DiscCol = disc,
            GstCol = gst,
            AmountCol = amount
        };
    }

    private static RawParsedRow? TryParseDelimitedRow(string raw, ColumnLayout layout)
    {
        var cols = raw.Split(" | ", StringSplitOptions.TrimEntries);
        if (cols.Length < 3 || layout.DescCol < 0 || layout.DescCol >= cols.Length)
            return null;

        var desc = StripSlNoPrefix(cols[layout.DescCol]);
        if (string.IsNullOrWhiteSpace(desc) || desc.Length < 2 || Regex.IsMatch(desc, @"^[\d\.\,\-\s]+$"))
            return null;

        decimal GetNum(int colIdx) => colIdx >= 0 && colIdx < cols.Length ? ParseFirstDecimal(cols[colIdx]) : 0m;
        string? GetText(int colIdx) => colIdx >= 0 && colIdx < cols.Length ? cols[colIdx].Trim() : null;

        var hsn = CleanHsn(GetText(layout.HsnCol));
        var batch = GetText(layout.BatchCol);
        var qty = GetNum(layout.QtyCol);
        var free = GetNum(layout.FreeCol);
        var mrp = GetNum(layout.MrpCol);
        var rate = GetNum(layout.RateCol);
        var disc = GetNum(layout.DiscCol);
        var gst = NormalizeGstRate(GetNum(layout.GstCol));
        var amount = GetNum(layout.AmountCol);

        if (qty <= 0m && rate <= 0m && amount <= 0m)
            return null;
        if (qty <= 0m && rate > 0m && amount > 0m)
            qty = Math.Round(amount / rate, 2);
        if (rate <= 0m && qty > 0m && amount > 0m)
            rate = Math.Round(amount / qty, 2);

        ExtractCodeAndBarcode(desc, out var cleanName, out var codeHint, out var barcodeHint);

        return new RawParsedRow(
            raw.Replace(" | ", "  "),
            cleanName,
            codeHint,
            barcodeHint,
            hsn,
            string.IsNullOrWhiteSpace(batch) ? null : batch,
            qty > 0m ? qty : 1m,
            free,
            rate,
            Math.Clamp(disc, 0m, 100m),
            mrp,
            gst,
            amount > 0m ? amount : Math.Round((qty > 0m ? qty : 1m) * rate, 2));
    }

    private static RawParsedRow? TryParseHeuristicLine(string raw)
    {
        var normalized = raw.Replace(" | ", "  ").Trim();
        // Require at least 2 numeric tokens at the tail (e.g., Qty & Rate or Qty & Amount) and text before them
        var tokens = Regex.Split(normalized, @"\s+").Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
        if (tokens.Length < 3) return null;

        // Strip optional leading serial number like "1", "01.", "1)"
        var startIdx = 0;
        if (Regex.IsMatch(tokens[0], @"^\d{1,3}[\.\)]?$"))
        {
            startIdx = 1;
        }
        if (tokens.Length - startIdx < 3) return null;

        // Find where trailing numeric columns start (allowing unit suffixes like "10", "5.00", "18%", "PCS", "NOS", "KG" near qty)
        var numericCols = new List<decimal>();
        var rawNumTokens = new List<string>();
        int firstNumericIdx = tokens.Length;

        for (var i = tokens.Length - 1; i >= startIdx; i--)
        {
            var t = tokens[i];
            if (IsUnitToken(t) && numericCols.Count > 0)
            {
                firstNumericIdx = i;
                continue;
            }

            if (TryParseNumberToken(t, out var val))
            {
                numericCols.Insert(0, val);
                rawNumTokens.Insert(0, t);
                firstNumericIdx = i;
            }
            else
            {
                break;
            }
        }

        if (numericCols.Count < 2 || firstNumericIdx <= startIdx)
            return null;

        var descTokens = tokens[startIdx..firstNumericIdx];
        var descRaw = string.Join(" ", descTokens).Trim();
        if (descRaw.Length < 2 || Regex.IsMatch(descRaw, @"^[\d\.\-\/\s]+$"))
            return null;

        // Heuristic filter against summary/footer lines
        var descLower = descRaw.ToLowerInvariant();
        if (descLower is "total" or "subtotal" or "sub total" or "cgst" or "sgst" or "igst" or "round off" or "discount" ||
            descLower.StartsWith("total "))
            return null;

        // Check if leading numeric column is a 4/6/8-digit HSN code (integer >= 1000 without decimals/%)
        string? hsn = null;
        if (numericCols.Count >= 3 && IsLikelyHsn(rawNumTokens[0]))
        {
            hsn = rawNumTokens[0];
            numericCols.RemoveAt(0);
            rawNumTokens.RemoveAt(0);
        }

        if (numericCols.Count < 2) return null;

        decimal qty = 1m, free = 0m, rate = 0m, disc = 0m, mrp = 0m, gst = 0m, amount = 0m;

        // Assign trailing numbers intelligently:
        // Common 2-col: [Qty, Amount/Rate]
        // Common 3-col: [Qty, Rate, Amount]
        // Common 4-col: [Qty, Rate, GST%/Disc%, Amount]
        // Common 5-col: [Qty, Rate, Disc%, GST%, Amount] or [Qty, MRP, Rate, GST%, Amount]
        amount = numericCols[^1];
        if (numericCols.Count == 2)
        {
            qty = numericCols[0];
            rate = qty > 0m ? Math.Round(amount / qty, 2) : amount;
        }
        else if (numericCols.Count == 3)
        {
            qty = numericCols[0];
            rate = numericCols[1];
        }
        else if (numericCols.Count == 4)
        {
            qty = numericCols[0];
            rate = numericCols[1];
            var mid = numericCols[2];
            if (IsStandardGstSlab(mid) || rawNumTokens[2].EndsWith('%'))
                gst = mid;
            else
                disc = mid <= 100m ? mid : 0m;
        }
        else
        {
            qty = numericCols[0];
            if (numericCols[1] > numericCols[2] && rawNumTokens[1].Contains('.') && numericCols.Count >= 5)
            {
                mrp = numericCols[1];
                rate = numericCols[2];
            }
            else
            {
                rate = numericCols[1];
                disc = numericCols[2] <= 100m ? numericCols[2] : 0m;
            }

            for (var k = 3; k < numericCols.Count - 1; k++)
            {
                var v = numericCols[k];
                if (gst == 0m && (rawNumTokens[k].EndsWith('%') || IsStandardGstSlab(v)))
                    gst = v;
                else if (disc == 0m && v <= 50m)
                    disc = v;
                else if (mrp == 0m && v >= rate)
                    mrp = v;
            }
        }

        if (qty <= 0m) qty = 1m;
        if (rate <= 0m && amount > 0m) rate = Math.Round(amount / qty, 2);

        ExtractCodeAndBarcode(descRaw, out var cleanName, out var codeHint, out var barcodeHint);
        var batchMatch = BatchHintRegex.Match(normalized);

        return new RawParsedRow(
            normalized,
            cleanName,
            codeHint,
            barcodeHint,
            hsn,
            batchMatch.Success ? batchMatch.Groups[1].Value : null,
            qty,
            free,
            rate,
            Math.Clamp(disc, 0m, 100m),
            mrp,
            gst,
            amount);
    }

    private static ParsedPdfPurchaseLineDto ScoreAndBuildLine(
        int lineNumber,
        RawParsedRow row,
        IReadOnlyList<ItemLookupRow> items)
    {
        var candidates = new List<ParsedPdfCandidateItemDto>();
        var normExtracted = NormalizeTokensText(row.Description);

        foreach (var item in items)
        {
            var score = 0;
            var reason = string.Empty;

            if (!string.IsNullOrWhiteSpace(row.BarcodeHint) &&
                !string.IsNullOrWhiteSpace(item.Barcode) &&
                string.Equals(item.Barcode.Trim(), row.BarcodeHint.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                score = 100;
                reason = "Exact Barcode Match";
            }
            else if (!string.IsNullOrWhiteSpace(row.CodeHint) &&
                     string.Equals(item.Code.Trim(), row.CodeHint.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                score = 98;
                reason = "Exact Item Code Match";
            }
            else if (string.Equals(NormalizeTokensText(item.Name), normExtracted, StringComparison.OrdinalIgnoreCase))
            {
                score = 95;
                reason = "Exact Name Match";
            }
            else
            {
                var sim = ComputeNameSimilarity(row.Description, item.Name);
                var hsnBoost = !string.IsNullOrWhiteSpace(row.HsnCode) &&
                               string.Equals(item.HsnCode, row.HsnCode, StringComparison.OrdinalIgnoreCase)
                    ? 12
                    : 0;
                score = Math.Min(92, sim + hsnBoost);
                if (score >= 25)
                {
                    reason = hsnBoost > 0 ? $"Fuzzy Name + Same HSN ({score}%)" : $"Name Similarity ({score}%)";
                }
            }

            if (score >= 25)
            {
                candidates.Add(new ParsedPdfCandidateItemDto(
                    item.Id,
                    item.Code,
                    item.Name,
                    item.Barcode,
                    item.HsnCode,
                    item.PurchaseRate,
                    item.SalesRate,
                    item.Mrp,
                    item.GstPercent,
                    score,
                    reason));
            }
        }

        var topCandidates = candidates
            .OrderByDescending(c => c.Score)
            .ThenBy(c => c.Name)
            .Take(5)
            .ToList();

        var best = topCandidates.FirstOrDefault();
        long? matchedId = null;
        string? matchedCode = null;
        string? matchedName = null;
        var confidence = "UNMATCHED";
        var bestScore = best?.Score ?? 0;

        if (best is not null && best.Score >= 55)
        {
            matchedId = best.Id;
            matchedCode = best.Code;
            matchedName = best.Name;
            confidence = best.Score >= 100 ? "EXACT_BARCODE"
                : best.Score >= 98 ? "EXACT_CODE"
                : best.Score >= 95 ? "EXACT_NAME"
                : "FUZZY_NAME";
        }

        return new ParsedPdfPurchaseLineDto(
            lineNumber,
            row.RawLine,
            row.Description,
            row.CodeHint,
            row.BarcodeHint,
            row.HsnCode,
            row.BatchNo,
            row.Quantity,
            row.FreeQuantity,
            row.Rate,
            row.DiscountPercent,
            row.Mrp,
            row.GstPercent,
            row.LineAmount,
            matchedId,
            matchedCode,
            matchedName,
            confidence,
            bestScore,
            topCandidates);
    }

    private static void ExtractCodeAndBarcode(string input, out string cleanName, out string? codeHint, out string? barcodeHint)
    {
        codeHint = null;
        barcodeHint = null;
        cleanName = input.Trim();

        // Detect bracketed code like "Paracetamol 500mg [PCM500]" or "SKU: ABC123"
        var bracketMatch = Regex.Match(cleanName, @"\[([A-Za-z0-9\-_]{2,24})\]|\(([A-Za-z0-9\-_]{2,24})\)$");
        if (bracketMatch.Success)
        {
            var token = bracketMatch.Groups[1].Success ? bracketMatch.Groups[1].Value : bracketMatch.Groups[2].Value;
            if (token.All(char.IsDigit) && token.Length >= 8)
                barcodeHint = token;
            else
                codeHint = token.ToUpperInvariant();
            cleanName = cleanName.Remove(bracketMatch.Index, bracketMatch.Length).Trim();
        }

        var barcodeMatch = BarcodeHintRegex.Match(cleanName);
        if (barcodeHint is null && barcodeMatch.Success)
        {
            var val = barcodeMatch.Value;
            if (val.All(char.IsDigit) && val.Length >= 8)
                barcodeHint = val;
            else if (codeHint is null && val.Any(char.IsLetter) && val.Any(char.IsDigit))
                codeHint = val.ToUpperInvariant();
        }
    }

    private static string StripSlNoPrefix(string value)
        => Regex.Replace(value.Trim(), @"^\d{1,3}[\.\)]\s+", string.Empty).Trim();

    private static string TrimHeaderNoise(string s)
        => s.Split(["GSTIN", "Ph:", "Phone", "Mob:", "Email"], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault()?.Trim(',', '-', ' ', ':') ?? s.Trim();

    private static string? CleanHsn(string? hsnText)
    {
        if (string.IsNullOrWhiteSpace(hsnText)) return null;
        var digits = new string(hsnText.Where(char.IsDigit).ToArray());
        return digits.Length is 4 or 6 or 8 ? digits : null;
    }

    private static bool IsLikelyHsn(string token)
        => token.All(char.IsDigit) && token.Length is 4 or 6 or 8 && !token.StartsWith("0");

    private static bool IsStandardGstSlab(decimal v)
        => v is 0m or 3m or 5m or 12m or 18m or 28m or 40m;

    private static decimal NormalizeGstRate(decimal raw)
        => raw is >= 0m and <= 40m ? raw : 0m;

    private static bool IsUnitToken(string t)
    {
        var lower = t.Trim('.', ',').ToLowerInvariant();
        return lower is "nos" or "no" or "pcs" or "pc" or "box" or "bx" or "kg" or "kgs" or "gm" or "g" or "ltr" or "l" or "ml" or "pkt" or "pack" or "bag" or "bags" or "set" or "pair" or "mtr" or "m" or "roll" or "dozen" or "dz" or "btl" or "unit" or "units";
    }

    private static bool TryParseNumberToken(string token, out decimal value)
    {
        value = 0m;
        var clean = token.Trim().TrimEnd('%', ',', ';').Replace("₹", "").Replace("Rs.", "", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(clean) || clean.Any(char.IsLetter))
            return false;
        return decimal.TryParse(clean, NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static decimal ParseFirstDecimal(string text)
    {
        var m = Regex.Match(text.Replace(",", ""), @"-?\d+(?:\.\d+)?");
        return m.Success && decimal.TryParse(m.Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var val) ? val : 0m;
    }

    private static decimal ParseDecimalSafe(string text)
        => decimal.TryParse(text.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var val) ? val : 0m;

    private static decimal? ExtractTrailingDecimal(string line)
    {
        var matches = Regex.Matches(line.Replace(",", ""), @"\b\d+(?:\.\d{1,2})?\b");
        if (matches.Count == 0) return null;
        return decimal.TryParse(matches[^1].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var val) ? val : null;
    }

    private static bool TryParseDate(string input, out DateOnly result)
    {
        string[] formats =
        [
            "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "dd.MM.yyyy", "yyyy-MM-dd", "yyyy/MM/dd",
            "dd/MM/yy", "dd-MM-yy", "dd MMM yyyy", "d MMM yyyy", "dd-MMM-yyyy", "d-MMM-yyyy", "dd MMMM yyyy"
        ];
        if (DateOnly.TryParseExact(input.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out result))
            return true;
        return DateOnly.TryParse(input.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out result);
    }

    private static string NormalizeTokensText(string text)
        => Regex.Replace(text.ToLowerInvariant(), @"[^a-z0-9]+", " ").Trim();

    private static int ComputeNameSimilarity(string a, string b)
    {
        var normA = NormalizeTokensText(a);
        var normB = NormalizeTokensText(b);
        if (string.IsNullOrEmpty(normA) || string.IsNullOrEmpty(normB)) return 0;
        if (normA == normB) return 95;
        if (normA.Contains(normB, StringComparison.Ordinal) || normB.Contains(normA, StringComparison.Ordinal))
        {
            var ratio = (double)Math.Min(normA.Length, normB.Length) / Math.Max(normA.Length, normB.Length);
            return Math.Clamp((int)Math.Round(68 + ratio * 24), 50, 92);
        }

        var tokensA = normA.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length > 1).ToHashSet();
        var tokensB = normB.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length > 1).ToHashSet();
        if (tokensA.Count == 0 || tokensB.Count == 0) return 0;

        var overlap = tokensA.Count(t => tokensB.Contains(t));
        if (overlap == 0)
        {
            // Prefix similarity fallback
            var prefixHits = tokensA.Count(ta => tokensB.Any(tb => tb.StartsWith(ta) || ta.StartsWith(tb)));
            return prefixHits == 0 ? 0 : Math.Min(60, prefixHits * 25);
        }

        var unionCount = tokensA.Union(tokensB).Count();
        var jaccard = (double)overlap / unionCount;
        var dice = (2.0 * overlap) / (tokensA.Count + tokensB.Count);
        return Math.Clamp((int)Math.Round((jaccard * 0.4 + dice * 0.6) * 90), 20, 91);
    }

    // -------------------------------------------------------------------------
    // Pure .NET 8 PDF Binary + Content Stream + ToUnicode CMap Text Extractor
    // -------------------------------------------------------------------------
    private sealed record PdfExtractionResult(int PageCount, IReadOnlyList<string> Lines);

    private static class PdfTextExtractor
    {
        private sealed record PdfIndirectObject(int ObjNum, string DictHeader, byte[] RawStreamBytes, bool IsFlate, bool IsObjStm);

        private sealed record PositionedSpan(double X, double Y, string Text);

        public static PdfExtractionResult Extract(byte[] pdfBytes)
        {
            var objects = ParseAllObjects(pdfBytes);

            // Parse compressed ObjStm objects (PDF 1.5+)
            var objStmList = objects.Values.Where(o => o.IsObjStm && o.RawStreamBytes.Length > 0).ToList();
            foreach (var stm in objStmList)
            {
                var decompressed = TryDecompress(stm.RawStreamBytes, stm.IsFlate);
                if (decompressed is not null)
                {
                    UnpackObjStm(stm.DictHeader, decompressed, objects);
                }
            }

            // Build global ToUnicode CMap dictionary keyed by indirect object number
            var cmapsByObj = new Dictionary<int, Dictionary<int, string>>();
            foreach (var obj in objects.Values)
            {
                if (obj.RawStreamBytes.Length == 0) continue;
                var streamBytes = TryDecompress(obj.RawStreamBytes, obj.IsFlate);
                if (streamBytes is null) continue;
                var text = Encoding.Latin1.GetString(streamBytes);
                if (text.Contains("beginbfchar", StringComparison.Ordinal) || text.Contains("beginbfrange", StringComparison.Ordinal))
                {
                    cmapsByObj[obj.ObjNum] = ParseToUnicodeCMap(text);
                }
            }

            // Build Font object -> ToUnicode CMap object lookup
            var fontToCmap = new Dictionary<int, Dictionary<int, string>>();
            foreach (var obj in objects.Values)
            {
                if (!obj.DictHeader.Contains("/ToUnicode", StringComparison.Ordinal)) continue;
                var m = Regex.Match(obj.DictHeader, @"/ToUnicode\s+(\d+)\s+\d+\s+R");
                if (m.Success && int.TryParse(m.Groups[1].Value, out var cmapObjNum) && cmapsByObj.TryGetValue(cmapObjNum, out var map))
                {
                    fontToCmap[obj.ObjNum] = map;
                }
            }

            // Find Page objects in document order
            var pageObjects = objects.Values
                .Where(o => Regex.IsMatch(o.DictHeader, @"/Type\s*/Page\b(?!s)"))
                .OrderBy(o => o.ObjNum)
                .ToList();

            var allLines = new List<string>();
            if (pageObjects.Count > 0)
            {
                foreach (var page in pageObjects)
                {
                    var fontCmapsForPage = ResolvePageFontCMaps(page.DictHeader, objects, fontToCmap);
                    var contentStreamIds = ExtractContentObjectIds(page.DictHeader);
                    var pageSpans = new List<PositionedSpan>();
                    foreach (var cid in contentStreamIds)
                    {
                        if (!objects.TryGetValue(cid, out var streamObj) || streamObj.RawStreamBytes.Length == 0)
                            continue;
                        var streamBytes = TryDecompress(streamObj.RawStreamBytes, streamObj.IsFlate);
                        if (streamBytes is null) continue;
                        var ops = Encoding.Latin1.GetString(streamBytes);
                        pageSpans.AddRange(ParseContentStream(ops, fontCmapsForPage));
                    }

                    // Fallback: scan inline page XObjects if main content was empty or delegates to Form XObject
                    foreach (Match xm in Regex.Matches(page.DictHeader, @"/XObject\s*<<([^>]+)>>"))
                    {
                        foreach (Match xr in Regex.Matches(xm.Groups[1].Value, @"(\d+)\s+\d+\s+R"))
                        {
                            if (int.TryParse(xr.Groups[1].Value, out var xid) && objects.TryGetValue(xid, out var xObj) &&
                                xObj.DictHeader.Contains("/Form", StringComparison.Ordinal) && xObj.RawStreamBytes.Length > 0)
                            {
                                var streamBytes = TryDecompress(xObj.RawStreamBytes, xObj.IsFlate);
                                if (streamBytes is not null)
                                {
                                    pageSpans.AddRange(ParseContentStream(Encoding.Latin1.GetString(streamBytes), fontCmapsForPage));
                                }
                            }
                        }
                    }

                    allLines.AddRange(ReconstructLines(pageSpans));
                }
            }
            else
            {
                // Generic fallback if /Type /Page tree isn't explicit
                foreach (var obj in objects.Values.OrderBy(o => o.ObjNum))
                {
                    if (obj.RawStreamBytes.Length == 0 || obj.IsObjStm) continue;
                    var streamBytes = TryDecompress(obj.RawStreamBytes, obj.IsFlate);
                    if (streamBytes is null) continue;
                    var ops = Encoding.Latin1.GetString(streamBytes);
                    if (ops.Contains("BT", StringComparison.Ordinal) && (ops.Contains("Tj", StringComparison.Ordinal) || ops.Contains("TJ", StringComparison.Ordinal)))
                    {
                        allLines.AddRange(ReconstructLines(ParseContentStream(ops, new Dictionary<string, Dictionary<int, string>>())));
                    }
                }
            }

            return new PdfExtractionResult(Math.Max(pageObjects.Count, allLines.Count > 0 ? 1 : 0), allLines);
        }

        private static Dictionary<int, PdfIndirectObject> ParseAllObjects(byte[] pdfBytes)
        {
            var result = new Dictionary<int, PdfIndirectObject>();
            var latin = Encoding.Latin1.GetString(pdfBytes);
            var objMatches = Regex.Matches(latin, @"(?m)(?:^|\s)(\d+)\s+\d+\s+obj\b");

            for (var i = 0; i < objMatches.Count; i++)
            {
                if (!int.TryParse(objMatches[i].Groups[1].Value, out var objNum))
                    continue;

                var bodyStart = objMatches[i].Index + objMatches[i].Length;
                var endSearchLimit = i + 1 < objMatches.Count ? objMatches[i + 1].Index : latin.Length;
                var endObjIdx = latin.IndexOf("endobj", bodyStart, StringComparison.Ordinal);
                if (endObjIdx < 0 || endObjIdx > endSearchLimit)
                    endObjIdx = endSearchLimit;

                var sliceLen = Math.Max(0, endObjIdx - bodyStart);
                var body = latin.Substring(bodyStart, sliceLen);

                var streamKeywordIdx = body.IndexOf("stream", StringComparison.Ordinal);
                var dictHeader = streamKeywordIdx >= 0 ? body[..streamKeywordIdx] : body;
                var rawStream = Array.Empty<byte>();

                if (streamKeywordIdx >= 0)
                {
                    var absStreamPos = bodyStart + streamKeywordIdx + "stream".Length;
                    if (absStreamPos < pdfBytes.Length && pdfBytes[absStreamPos] == '\r') absStreamPos++;
                    if (absStreamPos < pdfBytes.Length && pdfBytes[absStreamPos] == '\n') absStreamPos++;

                    var endStreamIdx = latin.IndexOf("endstream", absStreamPos, StringComparison.Ordinal);
                    if (endStreamIdx > absStreamPos && endStreamIdx <= endObjIdx)
                    {
                        var streamLen = endStreamIdx - absStreamPos;
                        while (streamLen > 0 && (pdfBytes[absStreamPos + streamLen - 1] == '\n' || pdfBytes[absStreamPos + streamLen - 1] == '\r'))
                        {
                            streamLen--;
                        }
                        rawStream = new byte[streamLen];
                        Buffer.BlockCopy(pdfBytes, absStreamPos, rawStream, 0, streamLen);
                    }
                }

                var isFlate = dictHeader.Contains("/FlateDecode", StringComparison.Ordinal);
                var isObjStm = dictHeader.Contains("/ObjStm", StringComparison.Ordinal);
                result[objNum] = new PdfIndirectObject(objNum, dictHeader, rawStream, isFlate, isObjStm);
            }

            return result;
        }

        private static void UnpackObjStm(string dictHeader, byte[] data, Dictionary<int, PdfIndirectObject> objects)
        {
            var nMatch = Regex.Match(dictHeader, @"/N\s+(\d+)");
            var firstMatch = Regex.Match(dictHeader, @"/First\s+(\d+)");
            if (!nMatch.Success || !firstMatch.Success) return;
            if (!int.TryParse(nMatch.Groups[1].Value, out var count) || !int.TryParse(firstMatch.Groups[1].Value, out var first))
                return;
            if (first >= data.Length) return;

            var headerPairs = Regex.Matches(Encoding.Latin1.GetString(data, 0, first), @"\d+");
            var textBody = Encoding.Latin1.GetString(data, first, data.Length - first);

            for (var i = 0; i + 1 < headerPairs.Count && i / 2 < count; i += 2)
            {
                if (!int.TryParse(headerPairs[i].Value, out var childId) ||
                    !int.TryParse(headerPairs[i + 1].Value, out var relOffset))
                    continue;
                if (relOffset >= textBody.Length) continue;

                var nextOffset = (i + 3 < headerPairs.Count && int.TryParse(headerPairs[i + 3].Value, out var no))
                    ? Math.Min(no, textBody.Length)
                    : textBody.Length;

                var chunk = textBody[relOffset..Math.Max(relOffset, nextOffset)];
                if (!objects.ContainsKey(childId))
                {
                    objects[childId] = new PdfIndirectObject(childId, chunk, Array.Empty<byte>(), false, false);
                }
            }
        }

        private static byte[]? TryDecompress(byte[] raw, bool isFlate)
        {
            if (!isFlate) return raw;
            try
            {
                using var input = new MemoryStream(raw);
                using var zlib = new ZLibStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                zlib.CopyTo(output);
                return output.ToArray();
            }
            catch
            {
                try
                {
                    if (raw.Length <= 2) return null;
                    using var input = new MemoryStream(raw, 2, raw.Length - 2);
                    using var deflate = new DeflateStream(input, CompressionMode.Decompress);
                    using var output = new MemoryStream();
                    deflate.CopyTo(output);
                    return output.ToArray();
                }
                catch
                {
                    return null;
                }
            }
        }

        private static Dictionary<string, Dictionary<int, string>> ResolvePageFontCMaps(
            string pageDict,
            Dictionary<int, PdfIndirectObject> objects,
            Dictionary<int, Dictionary<int, string>> fontToCmap)
        {
            var result = new Dictionary<string, Dictionary<int, string>>(StringComparer.Ordinal);
            var resourceBlock = pageDict;

            var resRef = Regex.Match(pageDict, @"/Resources\s+(\d+)\s+\d+\s+R");
            if (resRef.Success && int.TryParse(resRef.Groups[1].Value, out var resObjId) && objects.TryGetValue(resObjId, out var resObj))
            {
                resourceBlock = resObj.DictHeader;
            }

            var fontRef = Regex.Match(resourceBlock, @"/Font\s+(\d+)\s+\d+\s+R");
            if (fontRef.Success && int.TryParse(fontRef.Groups[1].Value, out var fontDictId) && objects.TryGetValue(fontDictId, out var fDictObj))
            {
                resourceBlock = fDictObj.DictHeader;
            }

            foreach (Match m in Regex.Matches(resourceBlock, @"/(F[A-Za-z0-9_\-\.]+)\s+(\d+)\s+\d+\s+R"))
            {
                if (int.TryParse(m.Groups[2].Value, out var fontObjId) && fontToCmap.TryGetValue(fontObjId, out var cmap))
                {
                    result[m.Groups[1].Value] = cmap;
                }
            }

            return result;
        }

        private static List<int> ExtractContentObjectIds(string pageDict)
        {
            var ids = new List<int>();
            var arrayMatch = Regex.Match(pageDict, @"/Contents\s*\[([^\]]+)\]");
            if (arrayMatch.Success)
            {
                foreach (Match r in Regex.Matches(arrayMatch.Groups[1].Value, @"(\d+)\s+\d+\s+R"))
                {
                    if (int.TryParse(r.Groups[1].Value, out var id)) ids.Add(id);
                }
                return ids;
            }

            var singleMatch = Regex.Match(pageDict, @"/Contents\s+(\d+)\s+\d+\s+R");
            if (singleMatch.Success && int.TryParse(singleMatch.Groups[1].Value, out var singleId))
            {
                ids.Add(singleId);
            }
            return ids;
        }

        private static Dictionary<int, string> ParseToUnicodeCMap(string cmapText)
        {
            var map = new Dictionary<int, string>();

            foreach (Match blk in Regex.Matches(cmapText, @"beginbfchar\s*(.*?)\s*endbfchar", RegexOptions.Singleline))
            {
                foreach (Match pair in Regex.Matches(blk.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                {
                    if (int.TryParse(pair.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                    {
                        map[code] = DecodeHexUnicode(pair.Groups[2].Value);
                    }
                }
            }

            foreach (Match blk in Regex.Matches(cmapText, @"beginbfrange\s*(.*?)\s*endbfrange", RegexOptions.Singleline))
            {
                foreach (Match range in Regex.Matches(blk.Groups[1].Value, @"<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>"))
                {
                    if (int.TryParse(range.Groups[1].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var start) &&
                        int.TryParse(range.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var end) &&
                        int.TryParse(range.Groups[3].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var dest))
                    {
                        for (var c = start; c <= end && (c - start) < 4096; c++)
                        {
                            map[c] = char.ConvertFromUtf32(dest + (c - start));
                        }
                    }
                }
            }

            return map;
        }

        private static string DecodeHexUnicode(string hex)
        {
            if (hex.Length % 2 != 0) hex = "0" + hex;
            var bytes = new byte[hex.Length / 2];
            for (var i = 0; i < bytes.Length; i++)
            {
                bytes[i] = byte.Parse(hex.AsSpan(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            return bytes.Length >= 2 && bytes.Length % 2 == 0
                ? Encoding.BigEndianUnicode.GetString(bytes)
                : Encoding.Latin1.GetString(bytes);
        }

        private static List<PositionedSpan> ParseContentStream(
            string content,
            Dictionary<string, Dictionary<int, string>> fontCMaps)
        {
            var spans = new List<PositionedSpan>();
            var tokens = TokenizePdfContent(content);
            var operandStack = new List<string>();

            double lineX = 0, lineY = 0, curX = 0, curY = 0, leading = 12;
            string currentFont = string.Empty;

            foreach (var tok in tokens)
            {
                if (tok.IsOperator)
                {
                    switch (tok.Value)
                    {
                        case "BT":
                            lineX = 0; lineY = 0; curX = 0; curY = 0;
                            break;
                        case "Tf":
                            if (operandStack.Count >= 2 && operandStack[^2].StartsWith('/'))
                                currentFont = operandStack[^2][1..];
                            break;
                        case "TL":
                            if (operandStack.Count >= 1 && TryParseDouble(operandStack[^1], out var tl))
                                leading = tl;
                            break;
                        case "Tm":
                            if (operandStack.Count >= 6 &&
                                TryParseDouble(operandStack[^2], out var tmx) &&
                                TryParseDouble(operandStack[^1], out var tmy))
                            {
                                lineX = tmx; lineY = tmy; curX = tmx; curY = tmy;
                            }
                            break;
                        case "Td":
                        case "TD":
                            if (operandStack.Count >= 2 &&
                                TryParseDouble(operandStack[^2], out var dx) &&
                                TryParseDouble(operandStack[^1], out var dy))
                            {
                                lineX += dx;
                                lineY += dy;
                                curX = lineX;
                                curY = lineY;
                                if (tok.Value == "TD") leading = -dy;
                            }
                            break;
                        case "T*":
                            lineY -= leading;
                            curX = lineX;
                            curY = lineY;
                            break;
                        case "Tj":
                            if (operandStack.Count >= 1)
                            {
                                var text = DecodeTextOperand(operandStack[^1], currentFont, fontCMaps);
                                if (!string.IsNullOrEmpty(text))
                                    spans.Add(new PositionedSpan(curX, curY, text));
                            }
                            break;
                        case "'":
                            lineY -= leading; curX = lineX; curY = lineY;
                            if (operandStack.Count >= 1)
                            {
                                var text = DecodeTextOperand(operandStack[^1], currentFont, fontCMaps);
                                if (!string.IsNullOrEmpty(text))
                                    spans.Add(new PositionedSpan(curX, curY, text));
                            }
                            break;
                        case "\"":
                            lineY -= leading; curX = lineX; curY = lineY;
                            if (operandStack.Count >= 3)
                            {
                                var text = DecodeTextOperand(operandStack[^1], currentFont, fontCMaps);
                                if (!string.IsNullOrEmpty(text))
                                    spans.Add(new PositionedSpan(curX, curY, text));
                            }
                            break;
                        case "TJ":
                            if (operandStack.Count >= 1)
                            {
                                var text = DecodeTjArray(operandStack[^1], currentFont, fontCMaps);
                                if (!string.IsNullOrEmpty(text))
                                    spans.Add(new PositionedSpan(curX, curY, text));
                            }
                            break;
                    }

                    operandStack.Clear();
                }
                else
                {
                    operandStack.Add(tok.Value);
                }
            }

            return spans;
        }

        private readonly record struct ContentToken(bool IsOperator, string Value);

        private static List<ContentToken> TokenizePdfContent(string s)
        {
            var tokens = new List<ContentToken>();
            var i = 0;
            var n = s.Length;

            while (i < n)
            {
                var c = s[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }

                if (c == '%')
                {
                    while (i < n && s[i] != '\n' && s[i] != '\r') i++;
                    continue;
                }

                // Literal string (...) handling nested parentheses and backslash escapes
                if (c == '(')
                {
                    var start = i;
                    var depth = 1;
                    i++;
                    while (i < n && depth > 0)
                    {
                        if (s[i] == '\\' && i + 1 < n) { i += 2; continue; }
                        if (s[i] == '(') depth++;
                        else if (s[i] == ')') depth--;
                        i++;
                    }
                    tokens.Add(new ContentToken(false, s[start..i]));
                    continue;
                }

                // Array [ ... ] (for TJ)
                if (c == '[')
                {
                    var start = i;
                    var depth = 1;
                    i++;
                    while (i < n && depth > 0)
                    {
                        if (s[i] == '(')
                        {
                            i++;
                            var pDepth = 1;
                            while (i < n && pDepth > 0)
                            {
                                if (s[i] == '\\' && i + 1 < n) { i += 2; continue; }
                                if (s[i] == '(') pDepth++;
                                else if (s[i] == ')') pDepth--;
                                i++;
                            }
                            continue;
                        }
                        if (s[i] == '[') depth++;
                        else if (s[i] == ']') depth--;
                        i++;
                    }
                    tokens.Add(new ContentToken(false, s[start..i]));
                    continue;
                }

                // Dict << ... >> or Hex string < ... >
                if (c == '<')
                {
                    if (i + 1 < n && s[i + 1] == '<')
                    {
                        var end = s.IndexOf(">>", i + 2, StringComparison.Ordinal);
                        i = end >= 0 ? end + 2 : n;
                        continue;
                    }
                    var start = i;
                    i++;
                    while (i < n && s[i] != '>') i++;
                    if (i < n) i++;
                    tokens.Add(new ContentToken(false, s[start..i]));
                    continue;
                }

                // Name or number or operator
                var tokStart = i;
                while (i < n && !char.IsWhiteSpace(s[i]) && s[i] is not ('(' or ')' or '<' or '>' or '[' or ']' or '%'))
                {
                    i++;
                }
                var word = s[tokStart..i];
                if (word.Length == 0) { i++; continue; }

                var isOp = !word.StartsWith('/') &&
                           word is not "true" and not "false" and not "null" &&
                           !TryParseDouble(word, out _);
                tokens.Add(new ContentToken(isOp, word));
            }

            return tokens;
        }

        private static string DecodeTjArray(string arrayToken, string font, Dictionary<string, Dictionary<int, string>> cmaps)
        {
            var sb = new StringBuilder();
            var inner = arrayToken.Length >= 2 ? arrayToken[1..^1] : arrayToken;
            var subTokens = TokenizePdfContent(inner);
            foreach (var t in subTokens)
            {
                if (t.Value.StartsWith('(') || t.Value.StartsWith('<'))
                {
                    sb.Append(DecodeTextOperand(t.Value, font, cmaps));
                }
                else if (TryParseDouble(t.Value, out var kern) && kern <= -220)
                {
                    sb.Append(' ');
                }
            }
            return sb.ToString();
        }

        private static string DecodeTextOperand(string operand, string font, Dictionary<string, Dictionary<int, string>> cmaps)
        {
            cmaps.TryGetValue(font, out var cmap);

            if (operand.StartsWith('<') && operand.EndsWith('>'))
            {
                var hex = Regex.Replace(operand[1..^1], @"\s+", string.Empty);
                if (hex.Length == 0) return string.Empty;

                if (cmap is not null && cmap.Count > 0)
                {
                    var step = cmap.Keys.Any(k => k > 255) || hex.Length % 4 == 0 ? 4 : 2;
                    if (hex.Length % step == 0)
                    {
                        var sb = new StringBuilder();
                        for (var i = 0; i < hex.Length; i += step)
                        {
                            if (int.TryParse(hex.AsSpan(i, step), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                sb.Append(cmap.TryGetValue(code, out var mapped) ? mapped : char.ConvertFromUtf32(code));
                            }
                        }
                        return sb.ToString();
                    }
                }

                return DecodeHexUnicode(hex);
            }

            if (operand.StartsWith('(') && operand.EndsWith(')'))
            {
                var raw = UnescapePdfLiteral(operand[1..^1]);
                if (cmap is not null && cmap.Count > 0)
                {
                    var sb = new StringBuilder(raw.Length);
                    foreach (var ch in raw)
                    {
                        sb.Append(cmap.TryGetValue(ch, out var mapped) ? mapped : ch);
                    }
                    return sb.ToString();
                }
                return raw;
            }

            return string.Empty;
        }

        private static string UnescapePdfLiteral(string s)
        {
            var sb = new StringBuilder(s.Length);
            for (var i = 0; i < s.Length; i++)
            {
                if (s[i] != '\\' || i + 1 >= s.Length)
                {
                    sb.Append(s[i]);
                    continue;
                }

                var next = s[++i];
                switch (next)
                {
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case '(': sb.Append('('); break;
                    case ')': sb.Append(')'); break;
                    case '\\': sb.Append('\\'); break;
                    case '\r':
                        if (i + 1 < s.Length && s[i + 1] == '\n') i++;
                        break;
                    case '\n': break;
                    default:
                        if (next is >= '0' and <= '7')
                        {
                            var oct = new StringBuilder();
                            oct.Append(next);
                            for (var k = 0; k < 2 && i + 1 < s.Length && s[i + 1] is >= '0' and <= '7'; k++)
                            {
                                oct.Append(s[++i]);
                            }
                            sb.Append((char)Convert.ToInt32(oct.ToString(), 8));
                        }
                        else
                        {
                            sb.Append(next);
                        }
                        break;
                }
            }
            return sb.ToString();
        }

        private static List<string> ReconstructLines(List<PositionedSpan> spans)
        {
            var result = new List<string>();
            if (spans.Count == 0) return result;

            // Sort top-to-bottom (higher PDF Y is higher on page), then left-to-right
            var sorted = spans
                .Where(s => !string.IsNullOrWhiteSpace(s.Text))
                .OrderByDescending(s => Math.Round(s.Y / 2.5) * 2.5)
                .ThenBy(s => s.X)
                .ToList();

            var rows = new List<List<PositionedSpan>>();
            foreach (var sp in sorted)
            {
                var targetRow = rows.LastOrDefault(r => Math.Abs(r[0].Y - sp.Y) <= 3.2);
                if (targetRow is null)
                {
                    rows.Add([sp]);
                }
                else
                {
                    targetRow.Add(sp);
                }
            }

            foreach (var row in rows)
            {
                row.Sort((a, b) => a.X.CompareTo(b.X));
                var sb = new StringBuilder();
                double? prevEndX = null;

                foreach (var sp in row)
                {
                    var text = sp.Text.Replace('\r', ' ').Replace('\n', ' ').Trim();
                    if (string.IsNullOrEmpty(text)) continue;

                    if (prevEndX.HasValue)
                    {
                        var gap = sp.X - prevEndX.Value;
                        if (gap > 16.0) sb.Append(" | ");
                        else if (gap > 2.0) sb.Append(' ');
                    }

                    sb.Append(text);
                    // Approximate glyph advance so consecutive spans on different columns get separated
                    prevEndX = sp.X + (text.Length * 4.5);
                }

                var finalLine = Regex.Replace(sb.ToString().Trim(), @" {2,}", " ");
                if (!string.IsNullOrWhiteSpace(finalLine))
                {
                    result.Add(finalLine);
                }
            }

            return result;
        }

        private static bool TryParseDouble(string s, out double val)
            => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out val);
    }
}
