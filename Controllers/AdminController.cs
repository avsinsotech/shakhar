using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using AVSBackend.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ExcelDataReader;
using System.Data;
using AVSBackend.Models;
using AVSBackend.DTOs;

namespace AVSBackend.Controllers
{
    [ApiExplorerSettings(IgnoreApi = true)]
    [Route("api/[controller]")]
    [ApiController]
    public class AdminController : ControllerBase
    {
        private readonly AppDbContext _context;

        public AdminController(AppDbContext context)
        {
            _context = context;
        }

        public class AdminLoginRequest
        {
            public string UserID { get; set; } = string.Empty;
            public string Password { get; set; } = string.Empty;
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] AdminLoginRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.UserID) || string.IsNullOrWhiteSpace(request.Password))
                return BadRequest(new { success = false, message = "UserID and Password are required." });

            var admin = await _context.Admins.FirstOrDefaultAsync(a => a.UserID == request.UserID && a.UserPassword == request.Password);
            
            if (admin == null)
                return Unauthorized(new { success = false, message = "Invalid credentials." });

            return Ok(new { success = true, message = "Login successful", token = Guid.NewGuid().ToString() });
        }

        [HttpGet("bank-details")]
        public async Task<IActionResult> GetBankDetails()
        {
            // Assuming we take the first config or BankCode=1
            var details = await _context.BankLogoDetails.FirstOrDefaultAsync() 
                         ?? await _context.BankLogoDetails.FirstOrDefaultAsync(b => b.BankCode == 1);
            
            if (details == null)
                return NotFound(new { success = false, message = "Bank details not found in database." });

            return Ok(new { success = true, data = details });
        }

        [HttpGet("dashboard-stats")]
        public async Task<IActionResult> GetDashboardStats()
        {
            var totalCustomers = await _context.AppUsers.CountAsync();
            
            // Timezone aware Today calculation (IST is UTC+5:30)
            var istInfo = TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
            var nowIst = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istInfo);
            var startOfToday = nowIst.Date;
            
            // Convert startOfToday back to UTC if the database uses UTC timestamps
            var startOfTodayUtc = TimeZoneInfo.ConvertTimeToUtc(startOfToday, istInfo);

            var todayUsers = await _context.AppUsers.CountAsync(c => c.CreatedDate >= startOfTodayUtc);
            var todayMemberships = await _context.MembershipApplications.CountAsync(m => m.SubmittedAt >= startOfTodayUtc);
            var todayLoans = await _context.LoanApplications.CountAsync(l => l.SubmittedAt >= startOfTodayUtc);
            var todaySavings = await _context.SavingsAccountApplications.CountAsync(s => s.SubmittedAt >= startOfTodayUtc);
            var todayFrd = await _context.FrdAccounts.CountAsync(f => f.CreatedAt >= startOfTodayUtc);
            var todayRd = await _context.RDAccounts.CountAsync(r => r.CreatedAt >= startOfTodayUtc);
            var todayPayments = await _context.MobileRechargeOrders.CountAsync(o => o.RechargeDate >= startOfTodayUtc)
                              + await _context.FastTagApplications.CountAsync(f => f.SubmittedAt >= startOfTodayUtc);

            var todayRecords = todayUsers + todayMemberships + todayLoans + todaySavings + todayFrd + todayRd + todayPayments;

            // Module-specific Unique Customer Counts
            var paymentCustomers = await _context.MobileRechargeOrders.Select(o => o.AppUserId).Distinct().CountAsync()
                                 + await _context.FastTagApplications.Select(o => o.AppUserId).Distinct().CountAsync();
            
            var loanCustomersCount = await _context.LoanApplications.Select(l => l.AppUserId).Distinct().CountAsync();
            var savingsCustomersCount = await _context.SavingsAccountApplications.Select(s => s.AppUserId).Distinct().CountAsync();
            var rdfdCustomersCount = await _context.FrdAccounts.Select(f => f.CustomerId).Distinct().CountAsync()
                               + await _context.RDAccounts.Select(r => r.CustomerId).Distinct().CountAsync();

            var pendingMemberships = await _context.MembershipApplications
                                                   .Where(m => m.Status == "Pending")
                                                   .CountAsync();

            var pendingLoans = await _context.LoanApplications
                                             .Where(l => l.Status == "Pending")
                                             .CountAsync();

            return Ok(new 
            { 
                success = true, 
                totalCustomers, 
                todayRecords,
                todayMemberships,
                todayLoans,
                todaySavings,
                todayDeposits = todayFrd + todayRd,
                todayPayments,
                pendingMemberships,
                pendingLoans,
                paymentCustomers,
                loanCustomers = loanCustomersCount,
                savingsCustomers = savingsCustomersCount,
                rdfdCustomers = rdfdCustomersCount
            });
        }

        [HttpGet("search")]
        public async Task<IActionResult> SearchCustomers([FromQuery] string? query, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
        {
            var baseQuery = _context.CustomerFullDetails.AsQueryable();

            // 1. Date range filtering (if either date is provided)
            if (fromDate.HasValue)
            {
                var startOfFrom = DateTime.SpecifyKind(fromDate.Value.Date, DateTimeKind.Utc);
                baseQuery = baseQuery.Where(c => c.CreatedDate >= startOfFrom);
            }

            if (toDate.HasValue)
            {
                var endOfTo = DateTime.SpecifyKind(toDate.Value.Date.AddDays(1).AddTicks(-1), DateTimeKind.Utc);
                baseQuery = baseQuery.Where(c => c.CreatedDate <= endOfTo);
            }

            // 2. Text Search filtering (if query is provided)
            if (!string.IsNullOrWhiteSpace(query))
            {
                query = query.Trim();
                bool isNumeric = int.TryParse(query, out int referenceId);

                baseQuery = baseQuery.Where(c => 
                    (isNumeric && c.ReferenceID == referenceId) ||
                    (c.AadharNumber != null && c.AadharNumber.Contains(query)) ||
                    (c.PanNumber != null && c.PanNumber.Contains(query)) ||
                    (c.MobileNumber != null && c.MobileNumber.Contains(query)) ||
                    (c.CIFID != null && c.CIFID.Contains(query)) ||
                    (c.FullName != null && c.FullName.Contains(query))
                );
            }

            // 3. Default behavior: If no query and NO date filters, show today's records
            if (string.IsNullOrWhiteSpace(query) && !fromDate.HasValue && !toDate.HasValue)
            {
                var startOfToday = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);
                baseQuery = baseQuery.Where(c => c.CreatedDate >= startOfToday);
            }

            var results = await baseQuery
                .OrderByDescending(c => c.CreatedDate)
                .Select(c => new {
                    referenceID = c.ReferenceID,
                    cifID = c.CIFID,
                    fullName = c.FullName,
                    mobileNumber = c.MobileNumber,
                    aadharNumber = c.AadharNumber,
                    panNumber = c.PanNumber,
                    createdDate = c.CreatedDate
                })
                .Take(100)
                .ToListAsync();

            return Ok(new { success = true, data = results });
        }

        [HttpPost("update-cifid")]
        public async Task<IActionResult> UpdateCIFID([FromBody] UpdateCIFIDRequest request)
        {
            if (request.ReferenceID <= 0)
                return BadRequest(new { success = false, message = "Invalid ReferenceID" });

            if (string.IsNullOrWhiteSpace(request.CIFID))
                return BadRequest(new { success = false, message = "CIF ID cannot be empty." });

            // Ensure uniqueness
            var existing = await _context.CustomerFullDetails.AnyAsync(c => c.CIFID == request.CIFID && c.ReferenceID != request.ReferenceID);
            if (existing)
                return BadRequest(new { success = false, message = $"The CIF ID '{request.CIFID}' is already assigned to another customer." });

            var customer = await _context.CustomerFullDetails.FindAsync(request.ReferenceID);
            if (customer == null)
                return NotFound(new { success = false, message = "Customer not found" });

            customer.CIFID = request.CIFID;
            await _context.SaveChangesAsync();

            return Ok(new { success = true, message = "CIFID updated successfully" });
        }

        public class UpdateCIFIDRequest
        {
            public int ReferenceID { get; set; }
            public string? CIFID { get; set; }
        }

        [HttpGet("ckyc-report")]
        public async Task<IActionResult> GetCKYCReport([FromQuery] string? status, [FromQuery] string? query, [FromQuery] string? branch)
        {
            try
            {
                // ONLY show Excel uploaded data for this specific report
                var baseQuery = _context.CustomerFullDetails.Where(c => c.IsExcelUploaded == true).AsQueryable();

                // 1. Branch Filter
                if (!string.IsNullOrWhiteSpace(branch) && branch != "All")
                {
                    baseQuery = baseQuery.Where(c => c.BranchName == branch);
                }

                // 2. Search Query
                if (!string.IsNullOrWhiteSpace(query))
                {
                    query = query.Trim();
                    baseQuery = baseQuery.Where(c => 
                        (c.FullName != null && c.FullName.Contains(query)) ||
                        (c.CIFID != null && c.CIFID.Contains(query)) ||
                        (c.AadharNumber != null && c.AadharNumber.Contains(query)) ||
                        (c.PanNumber != null && c.PanNumber.Contains(query)) ||
                        (c.MobileNumber != null && c.MobileNumber.Contains(query))
                    );
                }

                // 3. Map to projected object with calculated Status
                var reportQuery = baseQuery.Select(c => new {
                    referenceID = c.ReferenceID,
                    cifID = c.CIFID,
                    fullName = c.FullName,
                    mobileNumber = c.MobileNumber,
                    aadharNumber = c.AadharNumber,
                    panNumber = c.PanNumber,
                    branchName = c.BranchName,
                    createdDate = c.CreatedDate,
                    ckycStatus = (string.IsNullOrEmpty(c.AadharNumber) || string.IsNullOrEmpty(c.PanNumber)) ? "Pending" : "Completed"
                });

                // 4. Filter by Status (calculated field)
                if (!string.IsNullOrWhiteSpace(status) && status != "All")
                {
                    reportQuery = reportQuery.Where(r => r.ckycStatus == status);
                }

                var results = await reportQuery
                    .OrderByDescending(r => r.createdDate)
                    .ToListAsync();

                return Ok(new { success = true, data = results });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Error generating report: " + ex.Message });
            }
        }

        [HttpGet("branches")]
        public async Task<IActionResult> GetBranches()
        {
            try
            {
                var branches = await _context.CustomerFullDetails
                    .Where(c => !string.IsNullOrEmpty(c.BranchName))
                    .Select(c => c.BranchName!.Trim())
                    .Distinct()
                    .OrderBy(b => b)
                    .ToListAsync();

                return Ok(new { success = true, data = branches });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Error fetching branches: " + ex.Message });
            }
        }

        [HttpGet("download/{id}")]
        public async Task<IActionResult> DownloadCustomerZip(int id)
        {
            var customer = await _context.CustomerFullDetails.FindAsync(id);
            if (customer == null)
                return NotFound(new { success = false, message = "Customer not found" });

            using (var memoryStream = new MemoryStream())
            {
                using (var archive = new ZipArchive(memoryStream, ZipArchiveMode.Create, true))
                {
                    // Create a folder named after the Customer
                    string folderName = GetSafeFileName(customer.FullName.Trim());

                    // Create the directory entry (with trailing slash)
                    archive.CreateEntry($"{folderName}/");
                    
                    // Add OVD Images with 1:1 mapping to Types
                    string ovd1Name = !string.IsNullOrWhiteSpace(customer.OVDType_1) ? GetSafeFileName(customer.OVDType_1) : "OVD1";
                    string ovd2Name = !string.IsNullOrWhiteSpace(customer.OVDType_2) ? GetSafeFileName(customer.OVDType_2) : "OVD2";
                    string ovd3Name = !string.IsNullOrWhiteSpace(customer.OVDType_3) ? GetSafeFileName(customer.OVDType_3) : "OVD3";
                    string addrName = !string.IsNullOrWhiteSpace(customer.AddressProofType) ? GetSafeFileName(customer.AddressProofType) : "AddressProof";

                    if (customer.OVDImg1 != null && customer.OVDImg1.Length > 0)
                        AddZipEntry(archive, $"{folderName}/{ovd1Name}.jpg", customer.OVDImg1);
                    
                    if (customer.OVDImg2 != null && customer.OVDImg2.Length > 0)
                        AddZipEntry(archive, $"{folderName}/{ovd2Name}.jpg", customer.OVDImg2);
                    
                    if (customer.OVDImg3 != null && customer.OVDImg3.Length > 0)
                        AddZipEntry(archive, $"{folderName}/{ovd3Name}.jpg", customer.OVDImg3);
                    
                    if (customer.OVDImg4 != null && customer.OVDImg4.Length > 0)
                        AddZipEntry(archive, $"{folderName}/{addrName}.jpg", customer.OVDImg4);

                    if (customer.Form60_61_Img != null && customer.Form60_61_Img.Length > 0)
                        AddZipEntry(archive, $"{folderName}/Form_60_61.jpg", customer.Form60_61_Img);
                    
                    if (customer.Photo != null && customer.Photo.Length > 0)
                        AddZipEntry(archive, $"{folderName}/Photo.jpg", customer.Photo);

                    if (customer.Signature != null && customer.Signature.Length > 0)
                        AddZipEntry(archive, $"{folderName}/Signature.jpg", customer.Signature);
                }

                memoryStream.Position = 0;
                var fileName = $"{customer.ReferenceID}_{customer.CreatedDate:yyyyMMdd}.zip";
                return File(memoryStream.ToArray(), "application/zip", fileName);
            }
        }

        [HttpPost("upload-excel")]
        public async Task<IActionResult> UploadExcel(IFormFile file)
        {
            if (file == null || file.Length == 0)
                return BadRequest(new { success = false, message = "Please upload a valid Excel file." });

            System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);

            try
            {
                using (var stream = file.OpenReadStream())
                {
                    IExcelDataReader reader;
                    if (file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                        reader = ExcelReaderFactory.CreateCsvReader(stream);
                    else
                        reader = ExcelReaderFactory.CreateReader(stream);

                    using (reader)
                    {
                        var result = reader.AsDataSet(new ExcelDataSetConfiguration()
                        {
                            ConfigureDataTable = (_) => new ExcelDataTableConfiguration() { UseHeaderRow = false }
                        });

                        var table = result.Tables[0];
                        var customers = new List<CustomerFullDetails>();
                        var skippedRows = new List<object>();

                        // --- Dynamic Header Detection Logic ---
                        int headerRowIndex = -1;
                        var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                        // Scan first 10 rows to find headers
                        for (int r = 0; r < Math.Min(table.Rows.Count, 10); r++)
                        {
                            bool hasName = false, hasCif = false;
                            for (int c = 0; c < table.Columns.Count; c++)
                            {
                                string val = table.Rows[r][c]?.ToString()?.Trim() ?? "";
                                if (val.Equals("Name", StringComparison.OrdinalIgnoreCase)) hasName = true;
                                if (val.Equals("BankCustID", StringComparison.OrdinalIgnoreCase) || val.Equals("CIF ID", StringComparison.OrdinalIgnoreCase)) hasCif = true;
                            }
                            if (hasName || hasCif)
                            {
                                headerRowIndex = r;
                                for (int c = 0; c < table.Columns.Count; c++)
                                {
                                    string h = table.Rows[r][c]?.ToString()?.Trim() ?? "";
                                    if (!string.IsNullOrEmpty(h)) colMap[h] = c;
                                }
                                break;
                            }
                        }

                        if (headerRowIndex == -1)
                        {
                            return BadRequest(new { success = false, message = "Could not find headers (Name, BankCustID, etc.) in the Excel file. Please ensure your column names are correct." });
                        }
                        // --------------------------------------

                        // Pre-load existing records from DB (single query each) for performance
                        var existingAadharsSet = new HashSet<string>(
                            await _context.CustomerFullDetails.Where(c => c.AadharNumber != null).Select(c => c.AadharNumber!.Trim()).ToListAsync(),
                            StringComparer.OrdinalIgnoreCase);
                        var existingPansSet = new HashSet<string>(
                            await _context.CustomerFullDetails.Where(c => c.PanNumber != null).Select(c => c.PanNumber!.Trim().ToUpper()).ToListAsync(),
                            StringComparer.OrdinalIgnoreCase);
                        var existingCifsSet = new HashSet<string>(
                            await _context.CustomerFullDetails.Where(c => c.CIFID != null && c.CIFID != "").Select(c => c.CIFID!.Trim()).ToListAsync(),
                            StringComparer.OrdinalIgnoreCase);
                        var seenInSheet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        
                        int rowNumber = headerRowIndex + 1; // Start counting from header row

                        for (int r = headerRowIndex + 1; r < table.Rows.Count; r++)
                        {
                            rowNumber++;
                            var row = table.Rows[r];
                            string GetVal(string col) => colMap.ContainsKey(col) ? row[colMap[col]]?.ToString()?.Trim() ?? "" : "";

                            // Mapping logic based on your columns
                            string aadhar = GetVal("AADHAR NUMBER");
                            string pan    = GetVal("PAN");
                            string name   = !string.IsNullOrWhiteSpace(GetVal("Name")) ? GetVal("Name") : $"{GetVal("NameFirst")} {GetVal("NameLast")}".Trim();
                            string mobile = GetVal("Mobile");
                            bool hasError = false;

                           // 1. Name: required
                            if (string.IsNullOrWhiteSpace(name))
                            {
                                skippedRows.Add(new { row = rowNumber, column = "Name", value = name, reason = "Name is required." });
                                hasError = true;
                            }
                            
                            // 6. Mobile: required, 10 digits
                             if (!hasError)
                             {
                                 if (string.IsNullOrWhiteSpace(mobile))
                                 {
                                     skippedRows.Add(new { row = rowNumber, column = "Mobile", value = mobile, reason = "Mobile number is required." });
                                     hasError = true;
                                 }
                                 else if (!System.Text.RegularExpressions.Regex.IsMatch(mobile, @"^\d{10}$"))
                                 {
                                     skippedRows.Add(new { row = rowNumber, column = "Mobile", value = mobile, reason = $"Invalid Mobile '{mobile}'. Must be exactly 10 digits." });
                                     hasError = true;
                                 }
                             }

                             // CIF ID Uniqueness
                             if (!hasError)
                             {
                                 string cif = GetVal("BankCustID");
                                 if (!string.IsNullOrWhiteSpace(cif))
                                 {
                                     if (existingCifsSet.Contains(cif))
                                     {
                                         skippedRows.Add(new { row = rowNumber, column = "BankCustID", value = cif, reason = $"Same BankCustID '{cif}' for this customer '{name}' and row {rowNumber}" });
                                         hasError = true;
                                     }
                                     else if (seenInSheet.Contains(cif))
                                     {
                                         skippedRows.Add(new { row = rowNumber, column = "BankCustID", value = cif, reason = $"Duplicate BankCustID '{cif}' found within the Excel sheet for customer '{name}' at row {rowNumber}" });
                                         hasError = true;
                                     }
                                     else
                                     {
                                         seenInSheet.Add(cif);
                                     }
                                 }
                             }

                            if (hasError) continue;

                            // Build customer object with new mappings
                            string mergedAddress = $"{GetVal("AddressLine1")} {GetVal("AddressLine2")} {GetVal("AddressLine3")}".Trim();
                            
                            var customer = new CustomerFullDetails
                            {
                                AadharNumber = aadhar, 
                                PanNumber = pan, 
                                FullName = name,
                                CIFID = GetVal("BankCustID"), // Mapping BankCustID to CIFID
                                BranchCode = GetVal("BranchCode"),
                                BranchName = GetVal("Branch Name"),
                                FatherOrHusbandName = GetVal("NameMiddle"),
                                NameLast = GetVal("NameLast"),
                                NamePrefix = GetVal("NameFirst"), // Store NameFirst here if available
                                CurrentAddress = mergedAddress, 
                                CurrentCity = GetVal("City"),
                                CurrentDistrict = GetVal("District"), 
                                CurrentState = !string.IsNullOrWhiteSpace(GetVal("StateCode")) ? GetVal("StateCode") : "Maharashtra",
                                CurrentPinCode = GetVal("Pin"), 
                                CurrentCountry = !string.IsNullOrWhiteSpace(GetVal("ISO3166CountryCode")) ? GetVal("ISO3166CountryCode") : "India",
                                IsPermanentSame = true, // Default to true for Excel uploads
                                MobileNumber = mobile, 
                                Email = GetVal("Emailed"), 
                                Occupation = !string.IsNullOrWhiteSpace(GetVal("OccupationType")) ? GetVal("OccupationType") : "Service",
                                CreatedDate = DateTime.UtcNow,
                                IsExcelUploaded = true,
                                AnnualIncome = "Not Specified",
                                SourceOfFunds = "Not Specified",
                                MaritalStatus = "Single",
                                ResidentialStatus = "Resident",
                                Nationality = "Indian"
                            };

                            customers.Add(customer);
                            // Also add to in-memory sets to catch duplicates within the same file
                            if (!string.IsNullOrWhiteSpace(aadhar)) existingAadharsSet.Add(aadhar);
                            if (!string.IsNullOrWhiteSpace(pan)) existingPansSet.Add(pan.ToUpper());
                        }

                        if (customers.Any())
                        {
                            _context.CustomerFullDetails.AddRange(customers);
                            await _context.SaveChangesAsync();
                        }

                        return Ok(new
                        {
                            success = true,
                            imported = customers.Count,
                            skipped = skippedRows.Count,
                            skippedDetails = skippedRows
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Error processing Excel file: " + ex.Message });
            }
        }

        private string GetSafeFileName(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "Document";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                input = input.Replace(c, '_');
            }
            return input.Replace(" ", "_");
        }

        private void AddZipEntry(ZipArchive archive, string entryName, byte[] data)
        {
            var entry = archive.CreateEntry(entryName);
            using (var entryStream = entry.Open())
            {
                entryStream.Write(data, 0, data.Length);
            }
        }

        // --- App User Management & Tracking ---

        [HttpPost("app-users")]
        public async Task<IActionResult> CreateAppUser([FromBody] AppUser request)
        {
            if (string.IsNullOrWhiteSpace(request.Username) || 
                string.IsNullOrWhiteSpace(request.Password) || 
                string.IsNullOrWhiteSpace(request.FullName) ||
                string.IsNullOrWhiteSpace(request.MobileNo))
            {
                return BadRequest(new { success = false, message = "Username, Password, FullName, and Mobile Number are required." });
            }

            if (!IsStrongPassword(request.Password))
            {
                return BadRequest(new { success = false, message = "Password must be at least 8 characters long and contain at least one uppercase letter, one lowercase letter, one digit, and one special character (e.g., Harshad@123)." });
            }

            if (await _context.AppUsers.AnyAsync(u => u.Username == request.Username))
                return BadRequest(new { success = false, message = "Username already exists." });

            request.CreatedDate = DateTime.UtcNow;
            _context.AppUsers.Add(request);
            await _context.SaveChangesAsync();

            return Ok(new { success = true, message = "User created successfully." });
        }

        [HttpGet("app-users")]
        public async Task<IActionResult> GetAppUsers()
        {
            var users = await _context.AppUsers
                .OrderByDescending(u => u.CreatedDate)
                .Select(u => new {
                    u.UserID,
                    u.Username,
                    u.FullName,
                    u.BranchName,
                    u.MobileNo,
                    u.CreatedDate
                })
                .ToListAsync();

            return Ok(new { success = true, data = users });
        }

        [HttpGet("app-users/{userId}/stats")]
        public async Task<IActionResult> GetAppUserStats(int userId)
        {
            var user = await _context.AppUsers.FindAsync(userId);
            if (user == null) return NotFound(new { success = false, message = "User not found." });

            var submissions = await _context.CustomerFullDetails
                .Where(c => c.SubmittedByUserId == userId)
                .OrderByDescending(c => c.CreatedDate)
                .Select(c => new {
                    c.ReferenceID,
                    c.CIFID,
                    c.FullName,
                    c.CreatedDate
                })
                .ToListAsync();

            return Ok(new { 
                success = true, 
                data = new {
                    userId = user.UserID,
                    fullName = user.FullName,
                    totalSubmissions = submissions.Count,
                    submissions = submissions
                }
            });
        }

        [HttpPost("app-users/{userId}/reset-password")]
        public async Task<IActionResult> ResetAppUserPassword(int userId, [FromBody] AppUserPasswordResetRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.NewPassword))
            {
                return BadRequest(new { success = false, message = "New password cannot be empty." });
            }

            if (!IsStrongPassword(request.NewPassword))
            {
                return BadRequest(new { success = false, message = "Password must be at least 8 characters long and contain at least one uppercase letter, one lowercase letter, one digit, and one special character (e.g., Harshad@123)." });
            }

            var user = await _context.AppUsers.FindAsync(userId);
            if (user == null)
            {
                return NotFound(new { success = false, message = "User not found." });
            }

            user.Password = request.NewPassword;
            _context.Entry(user).Property(u => u.Password).IsModified = true;
            await _context.SaveChangesAsync();

            return Ok(new { success = true, message = "Password reset successfully." });
        }

        private bool IsStrongPassword(string password)
        {
            if (string.IsNullOrWhiteSpace(password)) return false;
            // Min 8 chars, 1 Uppercase, 1 Lowercase, 1 Digit, 1 Special Character
            var regex = new System.Text.RegularExpressions.Regex(@"^(?=.*[a-z])(?=.*[A-Z])(?=.*\d)(?=.*[@$!%*?&#])[A-Za-z\d@$!%*?&#]{8,}$");
            return regex.IsMatch(password);
        }
    }
}
