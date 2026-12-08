
using System.ComponentModel.DataAnnotations;

namespace OrderManagement.Models;

public class Customer
{
    public int Id { get; set; }

    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? Email { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsPremium { get; set; }

    public decimal CreditLimit { get; set; }

    public bool AllowOverLimit { get; set; }

    public decimal OutstandingBalance { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();

    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}
