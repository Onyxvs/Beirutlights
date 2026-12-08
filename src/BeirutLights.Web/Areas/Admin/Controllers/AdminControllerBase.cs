using System.Globalization;
using System.Text;
using BeirutLights.Web.Models;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace BeirutLights.Web.Areas.Admin.Controllers;

/// <summary>Every admin page: staff only, never indexed, flash messages after actions.</summary>
[Area("Admin")]
[Authorize(Policy = StaffRoles.AnyStaff)]
public abstract class AdminControllerBase : Controller
{
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers.CacheControl = "no-store";
        base.OnActionExecuting(context);
    }

    protected void Title(string title) =>
        ViewData["Seo"] = new SeoMeta($"{title} – لوحة التحكم", "لوحة تحكم أضواء بيروت", NoIndex: true);

    protected void Flash(string message, bool ok = true)
    {
        TempData["AdminFlash"] = message;
        TempData["AdminFlashOk"] = ok;
    }

    /// <summary>A CSV download (UTF-8 with BOM so Excel shows Arabic correctly).</summary>
    protected FileContentResult Csv(string fileName, IEnumerable<string> header, IEnumerable<IEnumerable<object?>> rows)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", header.Select(CsvCell)));
        foreach (var row in rows) sb.AppendLine(string.Join(",", row.Select(CsvCell)));
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return File(bytes, "text/csv; charset=utf-8", fileName);
    }

    /// <summary>Quotes a value and neutralises spreadsheet formulas (=, +, -, @ at the start), so exported customer text can't run.</summary>
    public static string CsvCell(object? value)
    {
        var text = value switch
        {
            null => "",
            decimal d => d.ToString("0.000", CultureInfo.InvariantCulture),
            DateTime dt => dt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? ""
        };
        if (value is string && text.Length > 0 && "=+-@\t\r".Contains(text[0])) text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
