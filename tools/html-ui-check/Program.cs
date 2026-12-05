// Uses the members generated from ui/*.html by the generator packed in DIR.Lib. If the generator did not load, or did
// not see the Namespace and ClassName metadata, this file does not compile.
using HtmlUiCheck.Panels;

// ui/settings.html: class Settings in the project's root namespace (HtmlUiCheck), linking settings.css.
var settings = new HtmlUiCheck.Settings();
var clicks = new List<string>();
settings.SaveClicked += () => clicks.Add("save");
settings.ResetAllClicked += () => clicks.Add("reset");
settings.DarkModeChanged += () => clicks.Add("dark=" + settings.DarkMode);
settings.UserNameChanged += () => clicks.Add("name=" + settings.UserName);

settings.DarkMode = true;
settings.UserName = "Ada";

string general = HtmlUiCheck.Settings.Screens.General;
string advanced = HtmlUiCheck.Settings.Screens.Advanced;

// ui/toolbar.html: the Namespace and ClassName metadata make it HtmlUiCheck.Panels.MainToolbar.
string json = MainToolbar.PrototypeJson;

// Touching Document runs Prototype.Load over the translation, so a page the loader rejects fails here.
_ = HtmlUiCheck.Settings.Document;
_ = MainToolbar.Document;

Console.WriteLine($"{general}, {advanced}, {json.Length} chars of toolbar JSON, {string.Join(' ', clicks)}");
