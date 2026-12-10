SITEFLOW — VISUAL STUDIO 2022 / .NET 8 EDITION

1. Open Visual Studio Installer.
2. Make sure "ASP.NET and web development" is installed.
3. Make sure .NET 8 SDK/targeting pack is installed.
4. Extract this project to D:\SiteFlowMvc (do not run directly inside the ZIP).
5. Open SiteFlowMvc.sln.
6. Build > Rebuild Solution.
7. Press the green SiteFlowMvc / HTTPS play button.

Before the first start of a new database, set these environment variables:
SITEFLOW_ADMIN_PASSWORD — initial super admin password
SITEFLOW_STAFF_PASSWORD — initial team-member password
SITEFLOW_CLIENT_PASSWORD — initial client password

Accounts:
Super admin / Web designer: admin-venceslava
Sys admin: sysadmin@siteflow.local
QA: qa@siteflow.local
Call center: callcenter@siteflow.local
Client view: client@arkodental.bg
Demo client with a live site: demo-client (demo.client@siteflow.local)
  Created on start when SITEFLOW_DEMO_CLIENT_PASSWORD (or SITEFLOW_CLIENT_PASSWORD) is set.
  Public site: /site/demo-uchilishte

Forgot a password? (existing database)
1. Set SITEFLOW_RESET_PASSWORDS=true.
2. Set the new password in the matching variable (SITEFLOW_ADMIN_PASSWORD, SITEFLOW_STAFF_PASSWORD
   and/or SITEFLOW_CLIENT_PASSWORD). Accounts whose variable is empty are left unchanged.
3. Start the app once. The console prints "[SiteFlow] Password reset for ..." per account.
4. Remove SITEFLOW_RESET_PASSWORDS again, otherwise passwords are reset on every start.
