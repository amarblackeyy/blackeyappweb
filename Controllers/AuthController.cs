using Microsoft.AspNetCore.Mvc;
using System.Data.SqlClient;
using System.Security.Cryptography;
using System.Text;

namespace ReportsAPI.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        // المستخدمين المسجلين (يمكن تغييرها من الإعدادات)
        private static List<UserAccount> _users = new List<UserAccount>
        {
            new UserAccount { Username = "admin", Password = HashPassword("admin123"), Role = "Admin", Name = "المدير" },
            new UserAccount { Username = "user", Password = HashPassword("user123"), Role = "User", Name = "مستخدم" }
        };

        // الجلسات النشطة
        private static Dictionary<string, UserSession> _sessions = new Dictionary<string, UserSession>();

        // إعدادات الاتصال
        private static string _serverName = ".\\SQLEXPRESS";
        private static string _databaseName = "bl";
        private static bool _useWindowsAuth = true;
        private static string _userName = "";
        private static string _password = "";

        // ═══════════════════════════════════════════════════════════
        // تسجيل الدخول
        // ═══════════════════════════════════════════════════════════
        [HttpPost("login")]
        public IActionResult Login([FromBody] LoginRequest request)
        {
            try
            {
                if (string.IsNullOrEmpty(request.Username) || string.IsNullOrEmpty(request.Password))
                {
                    return Ok(new { success = false, message = "يرجى إدخال اسم المستخدم وكلمة المرور" });
                }

                var hashedPassword = HashPassword(request.Password);
                var user = _users.FirstOrDefault(u => 
                    u.Username.ToLower() == request.Username.ToLower() && 
                    u.Password == hashedPassword);

                if (user == null)
                {
                    // محاولة تسجيل الدخول من قاعدة البيانات
                    user = AuthenticateFromDatabase(request.Username, request.Password);
                }

                if (user == null)
                {
                    return Ok(new { success = false, message = "اسم المستخدم أو كلمة المرور غير صحيحة" });
                }

                // إنشاء جلسة جديدة
                var token = GenerateToken();
                var session = new UserSession
                {
                    Token = token,
                    Username = user.Username,
                    Name = user.Name,
                    Role = user.Role,
                    LoginTime = DateTime.Now,
                    LastActivity = DateTime.Now,
                    IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown"
                };

                _sessions[token] = session;

                return Ok(new { 
                    success = true, 
                    message = $"مرحباً {user.Name}",
                    token = token,
                    user = new { user.Username, user.Name, user.Role }
                });
            }
            catch (Exception ex)
            {
                return Ok(new { success = false, message = "خطأ: " + ex.Message });
            }
        }

        // ═══════════════════════════════════════════════════════════
        // التحقق من الجلسة
        // ═══════════════════════════════════════════════════════════
        [HttpGet("verify")]
        public IActionResult Verify([FromHeader(Name = "Authorization")] string? token)
        {
            if (string.IsNullOrEmpty(token))
            {
                return Ok(new { valid = false });
            }

            token = token.Replace("Bearer ", "");
            
            if (_sessions.TryGetValue(token, out var session))
            {
                // تحديث وقت النشاط
                session.LastActivity = DateTime.Now;
                
                // التحقق من انتهاء الجلسة (8 ساعات)
                if ((DateTime.Now - session.LoginTime).TotalHours > 8)
                {
                    _sessions.Remove(token);
                    return Ok(new { valid = false, message = "انتهت الجلسة" });
                }

                return Ok(new { 
                    valid = true, 
                    user = new { session.Username, session.Name, session.Role }
                });
            }

            return Ok(new { valid = false });
        }

        // ═══════════════════════════════════════════════════════════
        // تسجيل الخروج
        // ═══════════════════════════════════════════════════════════
        [HttpPost("logout")]
        public IActionResult Logout([FromHeader(Name = "Authorization")] string? token)
        {
            if (!string.IsNullOrEmpty(token))
            {
                token = token.Replace("Bearer ", "");
                _sessions.Remove(token);
            }
            return Ok(new { success = true, message = "تم تسجيل الخروج" });
        }

        // ═══════════════════════════════════════════════════════════
        // إضافة مستخدم جديد
        // ═══════════════════════════════════════════════════════════
        [HttpPost("users/add")]
        public IActionResult AddUser([FromBody] UserAccount user, [FromHeader(Name = "Authorization")] string? token)
        {
            // التحقق من صلاحية المدير
            if (!IsAdmin(token))
            {
                return Ok(new { success = false, message = "غير مصرح لك بهذه العملية" });
            }

            if (_users.Any(u => u.Username.ToLower() == user.Username.ToLower()))
            {
                return Ok(new { success = false, message = "اسم المستخدم موجود مسبقاً" });
            }

            user.Password = HashPassword(user.Password);
            _users.Add(user);

            return Ok(new { success = true, message = "تم إضافة المستخدم بنجاح" });
        }

        // ═══════════════════════════════════════════════════════════
        // قائمة المستخدمين
        // ═══════════════════════════════════════════════════════════
        [HttpGet("users")]
        public IActionResult GetUsers([FromHeader(Name = "Authorization")] string? token)
        {
            if (!IsAdmin(token))
            {
                return Ok(new { success = false, message = "غير مصرح" });
            }

            var users = _users.Select(u => new { u.Username, u.Name, u.Role }).ToList();
            return Ok(new { success = true, users });
        }

        // ═══════════════════════════════════════════════════════════
        // حذف مستخدم
        // ═══════════════════════════════════════════════════════════
        [HttpDelete("users/{username}")]
        public IActionResult DeleteUser(string username, [FromHeader(Name = "Authorization")] string? token)
        {
            if (!IsAdmin(token))
            {
                return Ok(new { success = false, message = "غير مصرح" });
            }

            var user = _users.FirstOrDefault(u => u.Username.ToLower() == username.ToLower());
            if (user != null && user.Username.ToLower() != "admin")
            {
                _users.Remove(user);
                return Ok(new { success = true, message = "تم حذف المستخدم" });
            }

            return Ok(new { success = false, message = "لا يمكن حذف هذا المستخدم" });
        }

        // ═══════════════════════════════════════════════════════════
        // الجلسات النشطة
        // ═══════════════════════════════════════════════════════════
        [HttpGet("sessions")]
        public IActionResult GetSessions([FromHeader(Name = "Authorization")] string? token)
        {
            if (!IsAdmin(token))
            {
                return Ok(new { success = false, message = "غير مصرح" });
            }

            var sessions = _sessions.Values.Select(s => new {
                s.Username,
                s.Name,
                s.IpAddress,
                LoginTime = s.LoginTime.ToString("yyyy-MM-dd HH:mm"),
                LastActivity = s.LastActivity.ToString("HH:mm")
            }).ToList();

            return Ok(new { success = true, sessions });
        }

        // ═══════════════════════════════════════════════════════════
        // إعدادات الاتصال
        // ═══════════════════════════════════════════════════════════
        [HttpPost("settings")]
        public IActionResult SaveSettings([FromBody] ConnectionSettings settings, [FromHeader(Name = "Authorization")] string? token)
        {
            if (!IsAuthenticated(token))
            {
                return Ok(new { success = false, message = "يجب تسجيل الدخول أولاً" });
            }

            try
            {
                _serverName = settings.ServerName ?? ".\\SQLEXPRESS";
                _databaseName = settings.DatabaseName ?? "bl";
                _useWindowsAuth = settings.UseWindowsAuth;
                _userName = settings.UserName ?? "";
                _password = settings.Password ?? "";

                // اختبار الاتصال
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();

                return Ok(new { success = true, message = $"تم الاتصال بـ {_databaseName}" });
            }
            catch (Exception ex)
            {
                return Ok(new { success = false, message = ex.Message });
            }
        }

        [HttpGet("settings")]
        public IActionResult GetSettings([FromHeader(Name = "Authorization")] string? token)
        {
            if (!IsAuthenticated(token))
            {
                return Ok(new { success = false });
            }

            return Ok(new {
                success = true,
                serverName = _serverName,
                databaseName = _databaseName,
                useWindowsAuth = _useWindowsAuth,
                userName = _userName
            });
        }

        // ═══════════════════════════════════════════════════════════
        // دوال مساعدة
        // ═══════════════════════════════════════════════════════════
        public static string GetConnectionString()
        {
            if (_useWindowsAuth)
                return $"Server={_serverName};Database={_databaseName};Trusted_Connection=True;TrustServerCertificate=True;";
            else
                return $"Server={_serverName};Database={_databaseName};User Id={_userName};Password={_password};TrustServerCertificate=True;";
        }

        private static string HashPassword(string password)
        {
            using var sha256 = SHA256.Create();
            var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(password));
            return Convert.ToBase64String(bytes);
        }

        private static string GenerateToken()
        {
            var bytes = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(bytes);
            return Convert.ToBase64String(bytes).Replace("+", "").Replace("/", "").Replace("=", "");
        }

        private bool IsAuthenticated(string? token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            token = token.Replace("Bearer ", "");
            return _sessions.ContainsKey(token);
        }

        private bool IsAdmin(string? token)
        {
            if (string.IsNullOrEmpty(token)) return false;
            token = token.Replace("Bearer ", "");
            return _sessions.TryGetValue(token, out var session) && session.Role == "Admin";
        }

        private UserAccount? AuthenticateFromDatabase(string username, string password)
        {
            try
            {
                using var conn = new SqlConnection(GetConnectionString());
                conn.Open();
                
                var hashedPassword = HashPassword(password);
                var cmd = new SqlCommand(
                    "SELECT UserName, EmployeeName, Role FROM Users1 WHERE UserName = @User AND Password = @Pass", conn);
                cmd.Parameters.AddWithValue("@User", username);
                cmd.Parameters.AddWithValue("@Pass", hashedPassword);
                
                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    return new UserAccount
                    {
                        Username = reader["UserName"].ToString()!,
                        Name = reader["EmployeeName"]?.ToString() ?? username,
                        Role = reader["Role"]?.ToString() ?? "User",
                        Password = hashedPassword
                    };
                }
            }
            catch { }
            return null;
        }
    }

    // ═══════════════════════════════════════════════════════════
    // النماذج
    // ═══════════════════════════════════════════════════════════
    public class LoginRequest
    {
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
    }

    public class UserAccount
    {
        public string Username { get; set; } = "";
        public string Password { get; set; } = "";
        public string Name { get; set; } = "";
        public string Role { get; set; } = "User";
    }

    public class UserSession
    {
        public string Token { get; set; } = "";
        public string Username { get; set; } = "";
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public DateTime LoginTime { get; set; }
        public DateTime LastActivity { get; set; }
        public string IpAddress { get; set; } = "";
    }

    public class ConnectionSettings
    {
        public string? ServerName { get; set; }
        public string? DatabaseName { get; set; }
        public bool UseWindowsAuth { get; set; } = true;
        public string? UserName { get; set; }
        public string? Password { get; set; }
    }
}
