namespace OrangePdc;

static class Cases
{
    const string Admin = "/admin/viewSystemUsers";
    const string Pim = "/pim/viewEmployeeList";
    const string Leave = "/leave/viewLeaveList";
    const string Time = "/time/viewEmployeeTimesheet";
    const string Recruitment = "/recruitment/viewCandidates";

    public static Case[] All() =>
    [
        new(1, "Login form has both inputs", b => { b.InputBox(); b.PasswordBox(); }),
        new(2, "Password input is masked", b => b.MaskedPassword()),
        new(3, "Blank login shows required validation", b => b.BlankLogin()),
        new(4, "Forgot Password opens recovery form", b => b.Forgot()),
        new(5, "Fresh login starts with an empty password field", b => b.PasswordStartsEmpty()),
        new(6, "Valid login opens Dashboard", b => b.Login()),
        new(7, "Logout returns to login", b => { b.Login(); b.Logout(); }),
        new(8, "Dashboard shows Time at Work", b => { b.Login(); b.Text("Time at Work"); }),
        new(9, "Dashboard shows Quick Launch", b => { b.Login(); b.Text("Quick Launch"); }),
        new(10, "Dashboard lists the PIM module", b => { b.Login(); b.HasNav("PIM"); }),
        new(11, "Admin opens System Users search", b => { b.Login(); b.Nav("Admin", Admin); b.Field("Username"); }),
        new(12, "Admin role filter offers ESS", b => { b.Login(); b.Nav("Admin", Admin); b.DropdownHas("User Role", "ESS"); }),
        new(13, "Admin status filter offers Disabled", b => { b.Login(); b.Nav("Admin", Admin); b.DropdownHas("Status", "Disabled"); }),
        new(14, "Admin reset clears Username", b => { b.Login(); b.Nav("Admin", Admin); b.Filter("Username", "PDC-reset"); b.Button("Reset"); b.AssertEmpty("Username"); }),
        new(15, "Unknown Username returns no users", b => { b.Login(); b.Nav("Admin", Admin); b.Filter("Username", "pdc-no-such-user-722151"); b.Button("Search"); b.NoRecords(); }),
        new(16, "PIM shows the Employment Status filter", b => { b.Login(); b.Nav("PIM", Pim); b.Text("Employment Status"); }),
        new(17, "Unknown employee ID returns no employees", b => { b.Login(); b.Nav("PIM", Pim); b.Filter("Employee Id", "99999999"); b.Button("Search"); b.NoRecords(); }),
        new(18, "PIM reset clears Employee Id", b => { b.Login(); b.Nav("PIM", Pim); b.Filter("Employee Id", "99"); b.Button("Reset"); b.AssertEmpty("Employee Id"); }),
        new(19, "Add Employee opens name fields", b => { b.Login(); b.Nav("PIM", Pim); b.Top("Add Employee", "/pim/addEmployee"); b.Visible(BrowserSession.FirstName); b.Visible(BrowserSession.LastName); }),
        new(20, "Cancel Add Employee returns to PIM", b => { b.Login(); b.Nav("PIM", Pim); b.Top("Add Employee", "/pim/addEmployee"); b.Button("Cancel"); b.Route(Pim); }),
        new(21, "Leave module opens Leave List", b => { b.Login(); b.Nav("Leave", Leave); b.Text("Leave List"); }),
        new(22, "Leave List provides From and To date filters", b => { b.Login(); b.Nav("Leave", Leave); b.Text("From Date"); b.Text("To Date"); }),
        new(23, "Leave List shows the leave-status filter", b => { b.Login(); b.Nav("Leave", Leave); b.Text("Show Leave with Status"); }),
        new(24, "Leave List shows Reset and Search actions", b => { b.Login(); b.Nav("Leave", Leave); b.HasButton("Reset"); b.HasButton("Search"); }),
        new(25, "Leave List shows the Sub Unit filter", b => { b.Login(); b.Nav("Leave", Leave); b.Text("Sub Unit"); }),
        new(26, "Leave List offers the past-employee toggle", b => { b.Login(); b.Nav("Leave", Leave); b.Visible(OpenQA.Selenium.By.CssSelector(".oxd-switch-input")); }),
        new(27, "Time opens a timesheet screen", b => { b.Login(); b.Nav("Time", Time, "/time/viewTimeModule", "/time/defineTimesheetPeriod"); b.Text("Timesheet"); }),
        new(28, "Recruitment opens Candidates filters", b => { b.Login(); b.Nav("Recruitment", Recruitment); b.Text("Candidates"); b.Text("Job Title"); }),
        new(29, "Recruitment opens Vacancies", b => { b.Login(); b.Nav("Recruitment", Recruitment); b.Top("Vacancies", "/recruitment/viewJobVacancy"); b.Text("Vacancies"); }),
        new(30, "My Info opens Personal Details", b => { b.Login(); b.Visible(OpenQA.Selenium.By.XPath("//span[normalize-space(.)='My Info']")).Click(); b.Text("Personal Details"); b.Visible(BrowserSession.FirstName); })
    ];
}
