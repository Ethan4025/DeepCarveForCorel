using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using DeepCarve.Corel;
using DeepCarve.Corel.Connection;
using DeepCarve.Shared;
using Newtonsoft.Json;

namespace DeepCarve.Files
{
    /// <summary>
    /// More > Check order layout (docs\OrderLayout_Probe.md). One read-only GET /v1/order/{order_number} through the
    /// sign-in DeepCarve Files already has, turned at once into a layout with no value of the order in it
    /// (src\Shared\OrderLayout.cs), saved as Documents\DeepCarve\Support\order-layout-{order}.json.
    /// DeepCarve's answer is held in memory only, never written or logged, and dropped straight after.
    /// </summary>
    internal static class OrderLayoutProbe
    {
        private static readonly Regex OrderNumber = new Regex(@"^[A-Za-z0-9][A-Za-z0-9\-]{0,39}$", RegexOptions.CultureInvariant);

        public static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "DeepCarve", "Support");

        /// <summary>{ path, folder } or { error }.</summary>
        public static async Task<object> RunAsync(IDeepCarveClient client, DeepCarveSession session, string typed)
        {
            var number = (typed ?? "").Trim();
            if (!OrderNumber.IsMatch(number))
                return new { error = "Type the order number as it is on DeepCarve, for example 1234-26-0001." };
            if (session == null || !client.IsConnected) return new { error = "Sign in first." };

            ApiResult answer;
            try
            {
                // GET only: the same signed-in call the order list uses, nothing is sent to DeepCarve but the order number
                var url = DeepCarveSession.ApiBase + "/order/" + Uri.EscapeDataString(number);
                answer = await session.SendApiAsync(() => new HttpRequestMessage(HttpMethod.Get, url));
            }
            catch (NotSignedInException) { return new { error = "Sign in first." }; }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException)
            {
                return new { error = "DeepCarve could not be reached. Check the internet connection and try again." };
            }

            int status = answer.Status;
            string body = answer.Body;
            answer.Body = null;                                      // the answer lives in this method only
            try
            {
                if (OrderLayout.NotFound(status, body))
                    return new { error = "Order " + number + " was not found on DeepCarve." };
                if (status < 200 || status >= 300)
                    return new { error = "DeepCarve did not give the order (answer " + status + ")." };
                var layout = OrderLayout.Describe(status, body);
                if (layout == null)
                    return new { error = "DeepCarve answered, but not with order details (answer " + status + ")." };

                Directory.CreateDirectory(Folder);
                var path = Path.Combine(Folder, "order-layout-" + number + ".json");
                File.WriteAllText(path, layout.ToString(Formatting.Indented), new UTF8Encoding(false));
                Log.Write("order layout saved: " + path);
                return new { path, folder = Folder };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return new { error = "The layout file could not be saved in Documents\\DeepCarve\\Support." };
            }
            catch (Exception)
            {
                // a fixed message: no exception text (which could quote part of the answer) reaches the page or the log
                return new { error = "The order layout could not be made." };
            }
            finally { body = null; }
        }

        public static void OpenFolder()
        {
            Directory.CreateDirectory(Folder);
            Process.Start("explorer.exe", "\"" + Folder + "\"");
        }

        /// <summary>
        /// Added to the page by DeepCarve Files only (ui\index.html is shared with the CorelDRAW docker and is not changed):
        /// a "Check order layout" item at the bottom of the More (…) menu and the small box it opens.
        /// </summary>
        public const string PageScript = @"(function () {
  if (!window.chrome || !window.chrome.webview) return;
  var seq = 0, waiting = {};
  window.chrome.webview.addEventListener('message', function (e) {
    var m = e.data; try { if (typeof m === 'string') m = JSON.parse(m); } catch (_) { return; }
    if (m && m.id && waiting[m.id]) { var r = waiting[m.id]; delete waiting[m.id]; r(m.payload || {}); }
  });
  function ask(action, payload) {
    var id = 'olp' + (++seq);
    return new Promise(function (res) { waiting[id] = res; window.chrome.webview.postMessage(JSON.stringify({ id: id, action: action, payload: payload || {} })); });
  }
  function el(tag, css, text) { var x = document.createElement(tag); if (css) x.style.cssText = css; if (text != null) x.textContent = text; return x; }
  var box = null;
  function openBox() {
    if (box) { box.style.display = 'flex'; box.querySelector('input').focus(); return; }
    box = el('div', 'position:fixed;inset:0;background:rgba(17,24,39,.35);display:flex;align-items:center;justify-content:center;z-index:9999;font:13px Segoe UI,sans-serif');
    var card = el('div', 'background:#fff;border-radius:8px;padding:16px;width:min(340px,90vw);box-shadow:0 8px 30px rgba(0,0,0,.25);color:#111827');
    card.appendChild(el('div', 'font-weight:600;margin-bottom:6px', 'Check order layout'));
    card.appendChild(el('div', 'color:#6b7280;margin-bottom:10px', 'Reads one order from DeepCarve (nothing is changed there) and saves only its layout: no names, dates or text of the order.'));
    var input = el('input', 'width:100%;box-sizing:border-box;padding:6px 8px;border:1px solid #d1d5db;border-radius:6px;font:inherit');
    input.placeholder = 'Order number';
    card.appendChild(input);
    var msg = el('div', 'margin-top:10px;word-break:break-all;min-height:1em');
    card.appendChild(msg);
    var row = el('div', 'display:flex;gap:8px;justify-content:flex-end;margin-top:12px');
    var openF = el('button', 'display:none;background:none;border:0;color:#1d4ed8;cursor:pointer;margin-right:auto;font:inherit;padding:0', 'Open folder');
    var close = el('button', 'padding:6px 12px;border:1px solid #d1d5db;background:#fff;border-radius:6px;cursor:pointer;font:inherit', 'Close');
    var go = el('button', 'padding:6px 12px;border:0;background:#1f2a44;color:#fff;border-radius:6px;cursor:pointer;font:inherit', 'Check');
    row.appendChild(openF); row.appendChild(close); row.appendChild(go); card.appendChild(row);
    box.appendChild(card); document.body.appendChild(box);
    function run() {
      var n = input.value.trim(); if (!n || go.disabled) return;
      go.disabled = true; openF.style.display = 'none'; msg.style.color = '#6b7280'; msg.textContent = 'Reading the order…';
      ask('orderLayout', { orderNumber: n }).then(function (p) {
        go.disabled = false;
        if (p.error) { msg.style.color = '#b91c1c'; msg.textContent = p.error; return; }
        msg.style.color = '#111827'; msg.textContent = 'Saved: ' + p.path; openF.style.display = 'inline';
      });
    }
    go.addEventListener('click', run);
    input.addEventListener('keydown', function (e) { if (e.key === 'Enter') run(); if (e.key === 'Escape') box.style.display = 'none'; });
    close.addEventListener('click', function () { box.style.display = 'none'; });
    openF.addEventListener('click', function () { ask('openSupportFolder', {}).then(function (p) { if (p.error) { msg.style.color = '#b91c1c'; msg.textContent = p.error; } }); });
    box.addEventListener('click', function (e) { if (e.target === box) box.style.display = 'none'; });
    input.focus();
  }
  function addItem() {
    var menu = document.getElementById('menuPop');
    if (!menu || document.getElementById('olpItem')) return;
    var b = document.createElement('button');
    b.id = 'olpItem'; b.type = 'button'; b.textContent = 'Check order layout';
    b.addEventListener('click', function (e) { e.stopPropagation(); menu.hidden = true; openBox(); });
    menu.appendChild(b);
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', addItem); else addItem();
})();";
    }
}
