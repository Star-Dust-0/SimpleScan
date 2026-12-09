using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace SimpleScan.WinUI.Services;

/// <summary>
/// Arabic and English for the interface. The English text in the XAML is the key, so the two
/// languages stay side by side in one place and a missing entry simply stays English.
/// </summary>
public static class Localization
{
    public const string Arabic = "ar";
    public const string English = "en";

    public static bool IsArabic(string? language) => string.Equals(language, Arabic, StringComparison.OrdinalIgnoreCase);

    public static FlowDirection Direction(string? language) =>
        IsArabic(language) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    public static string Translate(string text, string? language)
    {
        if (string.IsNullOrWhiteSpace(text)) return text;
        if (IsArabic(language)) return ArabicText.TryGetValue(text, out var arabic) ? arabic : text;
        return EnglishText.TryGetValue(text, out var english) ? english : text;
    }

    /// <summary>Translates the words of an already built screen, in both directions.</summary>
    public static void Apply(DependencyObject root, string? language)
    {
        foreach (var element in Descendants(root))
        {
            switch (element)
            {
                case TextBlock text when !string.IsNullOrWhiteSpace(text.Text) && text.GetBindingExpression(TextBlock.TextProperty) == null:
                    text.Text = Translate(text.Text, language);
                    break;
                case Button button when button.Content is string buttonText:
                    button.Content = Translate(buttonText, language);
                    break;
                case HyperlinkButton link when link.Content is string linkText:
                    link.Content = Translate(linkText, language);
                    break;
                case CheckBox check when check.Content is string checkText:
                    check.Content = Translate(checkText, language);
                    break;
                case ToggleSwitch toggle when toggle.Header is string header:
                    toggle.Header = Translate(header, language);
                    break;
                case ComboBox combo:
                    foreach (var item in combo.Items)
                    {
                        if (item is ComboBoxItem comboItem && comboItem.Content is string itemText)
                            comboItem.Content = Translate(itemText, language);
                    }
                    break;
            }
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        if (count > 0)
        {
            for (int i = 0; i < count; i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
            yield break;
        }

        // A dialog that has not been shown yet has no visual tree, so read its declared content instead.
        foreach (var element in DeclaredChildren(root))
        {
            yield return element;
            foreach (var nested in Descendants(element)) yield return nested;
        }
    }

    private static IEnumerable<DependencyObject> DeclaredChildren(DependencyObject root)
    {
        switch (root)
        {
            case Panel panel:
                foreach (var child in panel.Children) yield return child;
                break;
            case Border border when border.Child != null:
                yield return border.Child;
                break;
            case ContentControl content when content.Content is DependencyObject contentRoot:
                yield return contentRoot;
                break;
            case ItemsControl items:
                foreach (var item in items.Items)
                {
                    if (item is DependencyObject element) yield return element;
                }
                break;
        }
    }

    private static readonly Dictionary<string, string> ArabicText = new(StringComparer.Ordinal)
    {
        ["Language"] = "اللغة",
        ["Looking for available scanners..."] = "جارٍ البحث عن الماسحات المتاحة...",
        ["Looking for scanners..."] = "جارٍ البحث عن الماسحات...",
        ["Select a scanner before scanning."] = "اختر ماسحًا قبل المسح.",
        ["Scan cancelled."] = "تم إلغاء المسح.",
        ["Scan cancelled. The scanner may still be finishing the current sheet."] = "تم إلغاء المسح. قد يكون الماسح لا يزال ينهي الورقة الحالية.",
        ["Scan failed: "] = "فشل المسح: ",
        ["Page deleted."] = "تم حذف الصفحة.",
        ["All pages cleared."] = "تم مسح كل الصفحات.",
        ["The scanner did not return any pages."] = "لم يُرجع الماسح أي صفحات.",
        ["The scanner you used last is not connected. Using "] = "الماسح الذي استخدمته آخر مرة غير موصول. جارٍ استخدام ",
        ["Could not look for scanners: "] = "تعذّر البحث عن الماسحات: ",
        ["Windows OCR is not available on this PC. Install a language pack to recognize text."] = "التعرف على النص غير متاح على هذا الجهاز. ثبّت حزمة لغة للتعرف على النص.",
        ["Windows OCR has no recognizer installed. Add one in Windows settings to recognize text."] = "لا يوجد محرّك تعرّف مثبّت. أضفه من إعدادات ويندوز.",
        ["OK"] = "موافق",
        ["Later"] = "لاحقًا",
        ["Install and restart"] = "تثبيت وإعادة التشغيل",
        ["PDF saved"] = "تم حفظ PDF",
        ["Images saved"] = "تم حفظ الصور",
        ["The document was saved to:"] = "تم حفظ المستند في:",
        [" saved to:"] = " محفوظة في:",
        ["The installer runs now and SimpleScan closes so its files can be replaced. Your settings and your saved scans stay where they are."] = "سيبدأ المثبّت الآن وسيُغلق SimpleScan لاستبدال ملفاته. إعداداتك وصفحاتك المحفوظة تبقى كما هي.",
        ["Scanner"] = "الماسح الضوئي",
        ["No scanner detected"] = "لم يتم العثور على ماسح",
        ["Scan settings"] = "إعدادات المسح",
        ["Item Type"] = "نوع العنصر",
        ["Page Sides"] = "أوجه الصفحة",
        ["Page Size"] = "مقاس الصفحة",
        ["Auto Orient"] = "ضبط الاتجاه تلقائيًا",
        ["Source"] = "المصدر",
        ["Resolution (ppi)"] = "الدقة (ppi)",
        ["Color mode"] = "وضع الألوان",
        ["More settings"] = "إعدادات أكثر",
        ["Recognize text (OCR)"] = "التعرف على النص (OCR)",
        ["Scan page"] = "امسح صفحة",
        ["Preview"] = "المعاينة",
        ["No pages"] = "لا توجد صفحات",
        ["No pages scanned yet"] = "لم يتم مسح أي صفحة بعد",
        ["Place a document on the scanner glass or in the feeder, then scan a page."] = "ضع المستند على زجاج الماسح أو في وحدة التغذية ثم امسح صفحة.",
        ["Scan now"] = "امسح الآن",
        ["Pages"] = "الصفحات",
        ["No pages yet"] = "لا توجد صفحات بعد",
        ["Clear"] = "مسح الكل",
        ["Add page"] = "إضافة صفحة",
        ["Scans another page with the selected scanner"] = "يمسح صفحة أخرى بالماسح المحدد",
        ["Save and export"] = "الحفظ والتصدير",
        ["Save location"] = "مكان الحفظ",
        ["Browse"] = "استعراض",
        ["Open folder"] = "فتح المجلد",
        ["Save as PDF"] = "حفظ كملف PDF",
        ["Save as images"] = "حفظ كصور",
        ["Copy recognized text"] = "نسخ النص المتعرف عليه",
        ["Settings"] = "الإعدادات",
        ["About"] = "حول التطبيق",
        ["About SimpleScan"] = "حول SimpleScan",
        ["Updates"] = "التحديثات",
        ["Check for updates"] = "البحث عن تحديثات",
        ["Automatically check for updates"] = "البحث عن التحديثات تلقائيًا",
        ["App theme"] = "مظهر التطبيق",
        ["Window effect"] = "تأثير النافذة",
        ["Scanners"] = "أجهزة المسح",
        ["Default save folder"] = "مجلد الحفظ الافتراضي",
        ["Change folder"] = "تغيير المجلد",
        ["Ask where to save each time"] = "اسأل عن مكان الحفظ في كل مرة",
        ["Text recognition language"] = "لغة التعرف على النص",
        ["Only languages installed in Windows are listed. Add more under Windows settings, Language and region."] = "تظهر فقط اللغات المثبتة في ويندوز. أضف غيرها من إعدادات ويندوز، اللغة والمنطقة.",
        ["Uncheck a scanner to keep it out of the list. The default is the one the app opens with."] = "أزل علامة أي ماسح لإخفائه من القائمة. الافتراضي هو الذي يفتح به التطبيق.",
        ["No OCR language installed"] = "لا توجد لغة OCR مثبتة",
        ["Not checked yet."] = "لم يتم الفحص بعد.",
        ["Windows OCR is not available on this PC."] = "التعرف على النص غير متاح على هذا الجهاز.",
        ["Done"] = "تم",
        ["Close"] = "إغلاق",
        ["Cancel"] = "إلغاء",
        ["Scan"] = "مسح",
        ["Image"] = "صورة",
        ["Document"] = "مستند",
        ["Destination"] = "الوجهة",
        ["Input Page Size"] = "مقاس صفحة الإدخال",
        ["Output Page Size"] = "مقاس صفحة الإخراج",
        ["Page Orientation"] = "اتجاه الصفحة",
        ["Merge"] = "دمج",
        ["Less"] = "أقل",
        ["On"] = "مفعّل",
        ["Off"] = "متوقف",
        ["1-sided"] = "وجه واحد",
        ["2-sided"] = "وجهان",
        ["Flatbed"] = "مسطح",
        ["Document Feeder"] = "وحدة التغذية",
        ["Color"] = "ألوان",
        ["Grayscale"] = "تدرج رمادي",
        ["Black & white"] = "أبيض وأسود",
        ["Match Windows"] = "حسب ويندوز",
        ["Light"] = "فاتح",
        ["Dark"] = "داكن",
        ["Default"] = "افتراضي",
        ["Auto"] = "تلقائي",
        ["Portrait"] = "طولي",
        ["Landscape"] = "عرضي",
        ["A4 (210 x 297 mm)"] = "A4 (210 × 297 مم)",
        ["Letter (216 x 279 mm)"] = "Letter (216 × 279 مم)",
        ["Legal (216 x 356 mm)"] = "Legal (216 × 356 مم)",
        ["Disabled (not in this version)"] = "معطّل (غير متاح في هذه النسخة)",
        ["A fast, native document scanner for Windows. No accounts, no telemetry, no background services."] = "ماسح مستندات سريع وأصلي لويندوز، بدون حسابات أو تتبّع أو خدمات في الخلفية.",
        ["Scans through WIA, recognizes text locally with Windows OCR, and exports searchable PDFs or JPG images."] = "يمسح عبر WIA، ويتعرف على النص محليًا باستخدام OCR في ويندوز، ويصدّر ملفات PDF قابلة للبحث أو صور JPG.",
        ["Licensed under the MIT License."] = "مرخّص تحت رخصة MIT.",
        ["Based on SimpleScan by Jorge (jorjanion)"] = "مبني على SimpleScan للمطوّر Jorge (jorjanion)",
        ["Project repository"] = "مستودع المشروع",
        ["Releases"] = "الإصدارات",
        ["Scanning..."] = "جارٍ المسح...",
    };

    private static readonly Dictionary<string, string> EnglishText =
        ArabicText.GroupBy(pair => pair.Value, StringComparer.Ordinal)
                  .ToDictionary(group => group.Key, group => group.First().Key, StringComparer.Ordinal);
}
