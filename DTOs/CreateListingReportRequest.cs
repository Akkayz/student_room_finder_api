using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace student_room_finder_api.DTOs
{
    public class CreateListingReportRequest
    {
        [Required]
        [Display(Name = "reasonType")]
        public string ReasonType { get; set; } = string.Empty;

        [Display(Name = "reasonText")]
        public string? ReasonText { get; set; }

        [Required]
        [Display(Name = "phone")]
        public string Phone { get; set; } = string.Empty;

        [Required]
        [EmailAddress]
        [Display(Name = "email")]
        public string Email { get; set; } = string.Empty;

    }
}
