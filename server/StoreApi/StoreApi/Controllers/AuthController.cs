using Microsoft.AspNetCore.Mvc;
using StoreApi.DTOs;
using StoreApi.Services;
using TrickyTrayAPI.DTOs;

namespace StoreApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : Controller
    {
        private readonly IUserService _Service;
        private readonly ILogger<AuthController> _logger;
        private readonly IConfiguration _configuration;

        public AuthController(
            IUserService userService,
            ILogger<AuthController> logger,
            IConfiguration configuration)
        {
            _Service = userService;
            _logger = logger;
            _configuration = configuration;
        }

        /// <summary>
        /// Authenticate user, return JWT in body AND set it as an HttpOnly cookie.
        /// </summary>
        [HttpPost("login")]
        [ProducesResponseType(typeof(LoginResponseDTO), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<LoginResponseDTO>> Login([FromBody] LoginRequestDTO loginDto)
        {
            if (string.IsNullOrWhiteSpace(loginDto.Email) || string.IsNullOrWhiteSpace(loginDto.Password))
                return BadRequest(new { message = "Email and password are required." });

            var result = await _Service.AuthenticateAsync(loginDto.Email, loginDto.Password);

            if (result == null)
            {
                _logger.LogWarning("Failed login attempt for {Email}", loginDto.Email);
                return Unauthorized(new { message = "Invalid email or password." });
            }

            // Set the JWT as an HttpOnly cookie so JavaScript cannot access it (XSS protection).
            // SameSite=Lax works for dev (HTTP). In production switch Secure=true + SameSite=None (requires HTTPS).
            var expiryMinutes = _configuration.GetValue<int>("JwtSettings:ExpiryMinutes", 60);
            Response.Cookies.Append("jwt_token", result.Token, new CookieOptions
            {
                HttpOnly = true,
                Secure = false,
                SameSite = SameSiteMode.Lax,
                Expires = DateTimeOffset.UtcNow.AddMinutes(expiryMinutes)
            });

            _logger.LogInformation("User {Email} logged in — jwt_token cookie set", loginDto.Email);
            return Ok(result);
        }

        /// <summary>
        /// Register a new user account.
        /// </summary>
        [HttpPost("register")]
        [ProducesResponseType(typeof(UserResponseDTO), StatusCodes.Status201Created)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<UserResponseDTO>> Register([FromBody] UserCreateDTO createDto)
        {
            try
            {
                var user = await _Service.CreateUserAsync(createDto);
                return CreatedAtAction(nameof(Register), new { id = user.Id }, user);
            }
            catch (ArgumentException ex) when (ex.Message.Contains("already registered"))
            {
                return Conflict(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// Clear the jwt_token HttpOnly cookie (client-side logout).
        /// </summary>
        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public IActionResult Logout()
        {
            Response.Cookies.Delete("jwt_token");
            _logger.LogInformation("jwt_token cookie cleared — user logged out");
            return Ok(new { message = "Logged out successfully." });
        }

        /// <summary>
        /// Send a password-reset link to the given email address.
        /// </summary>
        [HttpPost("forgot-password")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDTO dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Email))
                return BadRequest(new { message = "Email is required." });

            await _Service.ForgotPasswordAsync(dto.Email);
            return Ok(new { message = "אם הכתובת קיימת במערכת, נשלח אליה קישור לאיפוס הסיסמה." });
        }

        /// <summary>
        /// Reset the password using the one-time token received by email.
        /// </summary>
        [HttpPost("reset-password")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDTO dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Token) || string.IsNullOrWhiteSpace(dto.NewPassword))
                return BadRequest(new { message = "Token and new password are required." });

            var success = await _Service.ResetPasswordAsync(dto.Token, dto.NewPassword);
            if (!success)
                return BadRequest(new { message = "הקישור לאיפוס לא תקין או פג תוקפו." });

            return Ok(new { message = "הסיסמה שונתה בהצלחה." });
        }
    }
}
