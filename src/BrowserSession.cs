using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Support.UI;

namespace OrangePdc;

sealed class BrowserSession : IDisposable
{
    readonly IWebDriver driver;
    readonly WebDriverWait wait;
    readonly Config cfg;
    readonly Uri origin;
    const string Prefix = "/web/index.php";
    static readonly By UserName = By.CssSelector("input[name='username']");
    static readonly By Password = By.CssSelector("input[name='password']");
    static readonly By LoginButton = By.CssSelector("button[type='submit']");
    public static readonly By FirstName = By.CssSelector("input[name='firstName']");
    public static readonly By LastName = By.CssSelector("input[name='lastName']");

    public BrowserSession(Config config)
    {
        cfg = config;
        origin = new Uri(config.Url);
        var options = new ChromeOptions();
        if (!cfg.Headed) options.AddArgument("--headless=new");
        options.AddArguments("--window-size=1360,960", "--disable-dev-shm-usage", "--disable-background-networking", "--no-first-run");
        options.AddUserProfilePreference("credentials_enable_service", false);
        if (System.Environment.GetEnvironmentVariable("PDC_CHROME") is { Length: > 0 } bin) options.BinaryLocation = bin;
        var driverPath = System.Environment.GetEnvironmentVariable("PDC_CHROMEDRIVER");
        var service = string.IsNullOrWhiteSpace(driverPath) ? ChromeDriverService.CreateDefaultService() :
            ChromeDriverService.CreateDefaultService(Path.GetDirectoryName(Path.GetFullPath(driverPath))!, Path.GetFileName(driverPath));
        service.HideCommandPromptWindow = true;
        driver = new ChromeDriver(service, options, TimeSpan.FromSeconds(25));
        driver.Manage().Timeouts().PageLoad = TimeSpan.FromSeconds(20);
        wait = new WebDriverWait(new SystemClock(), driver, TimeSpan.FromSeconds(8), TimeSpan.FromMilliseconds(150));
        wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException));
    }

    bool AtExpectedOrigin(string url) => Uri.TryCreate(url, UriKind.Absolute, out var page) &&
        string.Equals(page.Scheme, origin.Scheme, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(page.Host, origin.Host, StringComparison.OrdinalIgnoreCase) && page.Port == origin.Port;

    // Reset the application cookies and return to login so each test starts from a known browser state.
    public void Reset()
    {
        if (driver.Url.StartsWith(cfg.Url + "/", StringComparison.OrdinalIgnoreCase)) driver.Manage().Cookies.DeleteAllCookies();
        driver.Navigate().GoToUrl(cfg.Url + Prefix + "/auth/login");
        Require(AtExpectedOrigin(driver.Url), "The lab redirected outside its configured origin.");
        Visible(UserName);
    }

    public IWebElement Visible(By by) => wait.Until(d => d.FindElements(by).FirstOrDefault(e => e.Displayed))
        ?? throw new InvalidOperationException("Visible element not found: " + by);
    IWebElement Exact(string tag, string expected) => Visible(By.XPath($"//{tag}[normalize-space(.)='{expected}']"));
    public void Text(string expected) => wait.Until(d => d.FindElement(By.TagName("body")).Text.Contains(expected, StringComparison.OrdinalIgnoreCase));
    public void Route(string path) => wait.Until(d => Uri.TryCreate(d.Url, UriKind.Absolute, out var u) && u.AbsolutePath.EndsWith(Prefix + path, StringComparison.OrdinalIgnoreCase));
    public void InputBox() => Visible(UserName);
    public void PasswordBox() => Visible(Password);
    public void PasswordStartsEmpty() => Require(string.IsNullOrEmpty(Visible(Password).GetDomProperty("value")), "Password field should start empty");
    public void MaskedPassword() => Require(Visible(Password).GetAttribute("type") == "password", "Password field should be masked");
    public void BlankLogin() { Visible(LoginButton).Click(); Text("Required"); Route("/auth/login"); }
    public void Forgot() { Exact("p", "Forgot your password?").Click(); Route("/auth/requestPasswordResetCode"); Text("Reset Password"); }
    public void Login()
    {
        Require(AtExpectedOrigin(driver.Url), "Refusing to enter lab credentials on a different origin.");
        var username = System.Environment.GetEnvironmentVariable("PDC_USERNAME");
        var password = System.Environment.GetEnvironmentVariable("PDC_PASSWORD");
        if (cfg.Target == "fixture") { username ??= "fixture_user"; password ??= "FixtureOnly123"; }
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Set PDC_USERNAME and PDC_PASSWORD for your lab account.");
        Visible(UserName).SendKeys(username);
        Visible(Password).SendKeys(password);
        Visible(LoginButton).Click();
        Route("/dashboard/index");
        Text("Dashboard");
    }
    public void Nav(string name, params string[] paths)
    {
        Exact("span", name).Click();
        wait.Until(d => Uri.TryCreate(d.Url, UriKind.Absolute, out var u) && paths.Any(path => u.AbsolutePath.EndsWith(Prefix + path, StringComparison.OrdinalIgnoreCase)));
    }
    public void Top(string name, string path)
    {
        Visible(By.XPath($"//nav//*[self::a or self::span][normalize-space(.)='{name}']")).Click();
        Route(path);
    }
    public void Button(string name) => Exact("button", name).Click();
    public void HasButton(string name) => Exact("button", name);
    public void Logout()
    {
        Visible(By.CssSelector(".oxd-userdropdown-tab")).Click();
        Exact("a", "Logout").Click();
        Route("/auth/login");
        InputBox();
    }
    public IWebElement Field(string label) => Visible(By.XPath($"//label[normalize-space(.)='{label}']/ancestor::div[contains(concat(' ',normalize-space(@class),' '),' oxd-input-group ')][1]//input"));
    public void Filter(string label, string value) => Field(label).SendKeys(value);
    public void AssertEmpty(string label) => wait.Until(_ => string.IsNullOrEmpty(Field(label).GetAttribute("value")));
    public void DropdownHas(string label, string choice)
    {
        Visible(By.XPath($"//label[normalize-space(.)='{label}']/ancestor::div[contains(concat(' ',normalize-space(@class),' '),' oxd-input-group ')][1]//*[contains(@class,'oxd-select-text')]")).Click();
        Visible(By.XPath($"//*[@role='option'][normalize-space(.)='{choice}']"));
    }
    public void HasNav(string label) => Exact("span", label);
    public void NoRecords() => wait.Until(d => d.FindElement(By.TagName("body")).Text.Contains("No Records Found", StringComparison.OrdinalIgnoreCase) ||
        d.FindElement(By.TagName("body")).Text.Contains("(0) Records Found", StringComparison.OrdinalIgnoreCase));
    public static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public void Dispose()
    {
        try { driver.Quit(); }
        catch (WebDriverException) { /* Test results still describe what ran. */ }
        finally { driver.Dispose(); }
    }
}
