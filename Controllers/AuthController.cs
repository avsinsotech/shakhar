using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using AVSBackend.Data;
using AVSBackend.DTOs;
using AVSBackend.Models;
using AVSBackend.Services;

namespace AVSBackend.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly ISmsService _smsService;
        private readonly IAadharService _aadharService;
        private readonly IPanService _panService;

        public AuthController(AppDbContext context, ISmsService smsService, IAadharService aadharService, IPanService panService)
        {
            _context = context;
            _smsService = smsService;
            _aadharService = aadharService;
            _panService = panService;
        }

        [HttpPost("verify-pan")]
        public async Task<IActionResult> VerifyPan([FromBody] PanVerifyRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var (success, message, fullResponse) = await _panService.VerifyPanAsync(request);
            if (!success)
            {
                return BadRequest(new { Message = "PAN verification failed.", Details = message, ProviderResponse = fullResponse });
            }

            // Persistence logic
            try
            {
                using var doc = JsonDocument.Parse(fullResponse);
                // if (doc.RootElement.TryGetProperty("data", out var data))
                var data = doc.RootElement;

if (doc.RootElement.TryGetProperty("data", out var innerData))
{
    data = innerData;
}
                {
                    var panData = new PanData
                    {
                        PanNumber = request.PanNumber,
                        ClientId = "101",
                        VerifiedBy = "AVS_API",
                        VerifiedDate = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc),
                        
                        Name = GetStringProperty(data, "full_name") ?? GetStringProperty(data, "name"),
                        FatherName = GetStringProperty(data, "father_name"),
                        DOB = DateTime.TryParse(GetStringProperty(data, "dob"), out var dob) ? dob : (DateTime?)null
                    };

                    var existing = await _context.PanDatas.FindAsync(request.PanNumber);
                    if (existing != null)
                    {
                        _context.Entry(existing).CurrentValues.SetValues(panData);
                    }
                    else
                    {
                        await _context.PanDatas.AddAsync(panData);
                    }
                    
                    await _context.SaveChangesAsync();
                    Console.WriteLine($"[PAN SUCCESS] Saved record for {request.PanNumber}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[PAN PERSIST ERROR]: {ex.Message}");
            }

            return Ok(new { Message = "PAN verified successfully.", Details = message, ProviderResponse = fullResponse });
        }

        [HttpPost("send-aadhar-otp")]
        public async Task<IActionResult> SendAadharOtp([FromBody] AadharSendOtpRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var (success, result) = await _aadharService.SendAadharOtpAsync(request.AadharNo);
            if (!success)
            {
                return StatusCode(500, new { Message = "Failed to send Aadhaar OTP.", Details = result });
            }

            return Ok(new { Message = "Aadhaar OTP sent successfully.", ClientId = result });
        }

        [HttpPost("verify-aadhar-otp")]
        public async Task<IActionResult> VerifyAadharOtp([FromBody] AadharVerifyRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var (success, result) = await _aadharService.VerifyAadharOtpAsync(request);
            if (!success)
            {
                return BadRequest(new { Message = "Aadhaar OTP verification failed.", Details = result });
            }

            // Persistence logic
            try
            {
                using var doc = JsonDocument.Parse(result);
                // if (doc.RootElement.TryGetProperty("data", out var data))
                var data = doc.RootElement;

if (doc.RootElement.TryGetProperty("data", out var innerData))
{
    data = innerData;
}
                {
                    Console.WriteLine($"[AADHAR DEBUG] Success Data: {data.GetRawText()}");

                    var aadharData = new AadharData
                    {
                        AadharNumber = request.AadharNo,
                        IsVerified = true,
                        VerifiedDate = DateTime.UtcNow,
                        VerifiedBy = "AVS_API",
                        VerifiedByClientID = _aadharService.LastClientId,
                        ClientId = "102", 
                        
                        Name = GetStringProperty(data, "full_name") ?? GetStringProperty(data, "name"),
                        Gender = GetStringProperty(data, "gender"),
                        AgeRange = GetStringProperty(data, "age_range"),
                        Address = GetStringProperty(data, "address"),
                        District = GetStringProperty(data, "district"),
                        State = GetStringProperty(data, "state"),
                        Zip = GetStringProperty(data, "zip"),
                        Country = GetStringProperty(data, "country") ?? "India",
                        MobileLastDigit = GetStringProperty(data, "mobile_hash"), 
                        IsMobile = data.TryGetProperty("has_mobile", out var pm) ? pm.GetBoolean() : (bool?)null
                    };

                    // Capture Aadhar Photo if available
                    string? photoBase64 = GetStringProperty(data, "profile_image") ?? GetStringProperty(data, "photo");
                    if (!string.IsNullOrEmpty(photoBase64))
                    {
                        try {
                            // Strip data:image/xxx;base64, if present
                            if (photoBase64.Contains(",")) photoBase64 = photoBase64.Split(',')[1];
                            aadharData.Photo_Image = Convert.FromBase64String(photoBase64);
                        } catch { /* Ignore invalid base64 */ }
                    }

                    var existing = await _context.AadharDatas.FindAsync(request.AadharNo);
                    if (existing != null)
                    {
                        _context.Entry(existing).CurrentValues.SetValues(aadharData);
                    }
                    else
                    {
                        await _context.AadharDatas.AddAsync(aadharData);
                    }
                    
                    await _context.SaveChangesAsync();
                    Console.WriteLine($"[AADHAR SUCCESS] Saved record for {request.AadharNo}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AADHAR PERSIST ERROR]: {ex.Message}");
                Console.WriteLine($"[AADHAR PERSIST TRACE]: {ex.StackTrace}");
            }

            return Ok(new { Message = "Aadhaar verified successfully.", ProviderResponse = result });
        }

        private string? GetStringProperty(JsonElement element, string propName)
        {
            if (element.TryGetProperty(propName, out var prop))
            {
                if (prop.ValueKind == JsonValueKind.String)
                    return prop.GetString();
                else if (prop.ValueKind == JsonValueKind.Object || prop.ValueKind == JsonValueKind.Array)
                    return prop.GetRawText();
                else if (prop.ValueKind == JsonValueKind.Null)
                    return null;
                else
                    return prop.ToString();
            }
            return null;
        }

        [HttpPost("send-otp")]
        public async Task<IActionResult> SendOtp([FromBody] SendOtpRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            string otp = new Random().Next(100000, 999999).ToString();

            var otpRecord = new OtpRecord
            {
                MobileNumber = request.PhoneNumber,
                OTP = otp,
                ExpiryTime = DateTime.UtcNow.AddMinutes(5),
                IsVerified = false,
                CreatedTime = DateTime.UtcNow,
                AttemptCount = 0
            };

            _context.OtpRecords.Add(otpRecord);
            await _context.SaveChangesAsync();

            bool smsSent = await _smsService.SendOtpAsync(request.PhoneNumber, otp);
            if (!smsSent)
                return StatusCode(500, "Failed to send SMS.");

            return Ok(new { Message = "OTP sent successfully." });
        }

        [HttpPost("verify-otp")]
        public async Task<IActionResult> VerifyOtp([FromBody] VerifyOtpRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            var record = await _context.OtpRecords
                .Where(r => r.MobileNumber == request.PhoneNumber && r.OTP == request.OtpCode && !r.IsVerified)
                .OrderByDescending(r => r.CreatedTime)
                .FirstOrDefaultAsync();

            if (record == null || record.ExpiryTime < DateTime.UtcNow)
                return BadRequest("Invalid or expired OTP.");

            record.IsVerified = true;
            await _context.SaveChangesAsync();

            // Generate a smaller unique Reference ID (Record ID + 3 random digits)
            string uniqueRef = $"{record.Id}{new Random().Next(100, 999)}";

            return Ok(new 
            { 
                Success = true,
                Message = "Login successful.", 
                ReferenceID = uniqueRef 
            });
        }

        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpPost("app-login")]
        public async Task<IActionResult> AppUserLogin([FromBody] AppUserLoginRequest request)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            // Using case-insensitive check by default in EF Core mapping (unless collation is set to case-sensitive)
            var user = await _context.AppUsers
                .FirstOrDefaultAsync(u => u.Username == request.Username && u.Password == request.Password && u.IsActive);

            if (user == null)
            {
                return Unauthorized(new { Success = false, Message = "Invalid username or password, or user is inactive." });
            }

            return Ok(new 
            { 
                Success = true, 
                Message = "Login successfully",
                Data = new 
                {
                    UserID = user.UserID,
                    Username = user.Username,
                    FullName = user.FullName,
                    BranchName = user.BranchName
                }
            });
        }

        // ─────────────────────────────────────────────────────────────────────
        // ── NEW CUSTOMER AUTH (PIN + MOBILE) ─────────────────────────────────
        // ─────────────────────────────────────────────────────────────────────

        [HttpPost("register/send-otp")]
        public async Task<IActionResult> RegisterSendOtp([FromBody] RegisterSendOtpRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // Check if mobile already exists
            var exists = await _context.AppUsers.AnyAsync(u => u.MobileNo == request.MobileNo);
            if (exists)
            {
                return BadRequest(new { Success = false, Message = "Mobile number already exists." });
            }

            // Reuse the existing generic SendOtp logic but wrapped
            return await SendOtp(new SendOtpRequest { PhoneNumber = request.MobileNo });
        }


        [HttpPost("register/complete")]
        public async Task<IActionResult> RegisterComplete([FromBody] RegisterCompleteRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // 1. Verify OTP
            var record = await _context.OtpRecords
                .Where(r => r.MobileNumber == request.MobileNo && r.OTP == request.Otp && !r.IsVerified)
                .OrderByDescending(r => r.CreatedTime)
                .FirstOrDefaultAsync();

            if (record == null || record.ExpiryTime < DateTime.UtcNow)
                return BadRequest(new { Success = false, Message = "Invalid or expired OTP." });

            record.IsVerified = true;
            await _context.SaveChangesAsync();

            return Ok(new 
            { 
                Success = true, 
                Message = "OTP verified successfully. Please proceed to set your PIN."
            });
        }

        [HttpPost("register/set-pin")]
        public async Task<IActionResult> RegisterSetPin([FromBody] RegisterSetPinRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // 1. Check if user already exists
            var exists = await _context.AppUsers.AnyAsync(u => u.MobileNo == request.MobileNo);
            if (exists)
            {
                return BadRequest(new { Success = false, Message = "User already registered with this mobile number." });
            }

            // 2. Security Check: Ensure OTP was recently verified for this mobile number
            var verifiedOtp = await _context.OtpRecords
                .Where(r => r.MobileNumber == request.MobileNo && r.IsVerified && r.CreatedTime > DateTime.UtcNow.AddMinutes(-15))
                .OrderByDescending(r => r.CreatedTime)
                .FirstOrDefaultAsync();

            if (verifiedOtp == null)
            {
                return BadRequest(new { Success = false, Message = "Session expired or OTP not verified. Please verify OTP again." });
            }

            // 3. Create User with 4-digit PIN
            var newUser = new AppUser
            {
                Username = request.MobileNo,
                MobileNo = request.MobileNo,
                MobileNumber = request.MobileNo,
                Pin = request.Pin,
                Password = "PIN_USER",
                FullName = "New Customer", // Default until profile update
                IsActive = true,
                CreatedDate = DateTime.UtcNow
            };

            _context.AppUsers.Add(newUser);
            await _context.SaveChangesAsync();

            return Ok(new 
            { 
                Success = true, 
                Message = "Account created and PIN set successfully.",
                AppUserId = newUser.UserID
            });
        }

        [HttpPost("login/pin")]
        public async Task<IActionResult> LoginWithPin([FromBody] LoginWithPinRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            var user = await _context.AppUsers
                .FirstOrDefaultAsync(u => u.MobileNo == request.MobileNo && u.Pin == request.Pin && u.IsActive);

            if (user == null)
            {
                return Unauthorized(new { Success = false, Message = "Invalid mobile number or PIN." });
            }

            // Check if user has a completed/submitted Membership Application (Approved or Pending)
            var isMembershipCompleted = await _context.MembershipApplications
                .AnyAsync(m => m.AppUserId == user.UserID && 
                              (m.Status == ApplicationStatus.Approved || m.Status == ApplicationStatus.Pending));

            return Ok(new 
            { 
                Success = true, 
                Message = "Login successful.",
                Data = new 
                {
                    AppUserId = user.UserID,
                    MobileNo = user.MobileNo,
                    FullName = user.FullName,
                    IsMembershipCompleted = isMembershipCompleted
                }
            });
        }

        [HttpPost("forgot-pin/send-otp")]
        public async Task<IActionResult> ForgotPinSendOtp([FromBody] ForgotPinSendOtpRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // Check if user exists
            var exists = await _context.AppUsers.AnyAsync(u => u.MobileNo == request.MobileNo);
            if (!exists)
            {
                return NotFound(new { Success = false, Message = "User not found with this mobile number." });
            }

            return await SendOtp(new SendOtpRequest { PhoneNumber = request.MobileNo });
        }

        [HttpPost("forgot-pin/reset")]
        public async Task<IActionResult> ForgotPinReset([FromBody] ForgotPinResetRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // 1. Verify OTP
            var record = await _context.OtpRecords
                .Where(r => r.MobileNumber == request.MobileNo && r.OTP == request.Otp && !r.IsVerified)
                .OrderByDescending(r => r.CreatedTime)
                .FirstOrDefaultAsync();

            if (record == null || record.ExpiryTime < DateTime.UtcNow)
                return BadRequest(new { Success = false, Message = "Invalid or expired OTP." });

            record.IsVerified = true;
            await _context.SaveChangesAsync();

            return Ok(new { Success = true, Message = "OTP verified successfully. Please proceed to set your new PIN." });
        }

        [HttpPost("forgot-pin/set-pin")]
        public async Task<IActionResult> ForgotPinSetPin([FromBody] ForgotPinSetPinRequest request)
        {
            if (!ModelState.IsValid) return BadRequest(ModelState);

            // 1. Security Check: Ensure OTP was recently verified for this mobile number
            var verifiedOtp = await _context.OtpRecords
                .Where(r => r.MobileNumber == request.MobileNo && r.IsVerified && r.CreatedTime > DateTime.UtcNow.AddMinutes(-15))
                .OrderByDescending(r => r.CreatedTime)
                .FirstOrDefaultAsync();

            if (verifiedOtp == null)
            {
                return BadRequest(new { Success = false, Message = "Session expired or OTP not verified. Please verify OTP again." });
            }

            // 2. Update PIN
            var user = await _context.AppUsers.FirstOrDefaultAsync(u => u.MobileNo == request.MobileNo);
            if (user == null) 
            {
                return NotFound(new { Success = false, Message = "User not found." });
            }

            user.Pin = request.NewPin;
            await _context.SaveChangesAsync();

            return Ok(new { Success = true, Message = "PIN updated successfully. You can now login with your new PIN." });
        }
    }
}
