using System.ComponentModel.DataAnnotations;
using SampleTwitter.API.Models;

namespace SampleTwitter.API.DTOs.RequestDTOs;

public class EditMessageRequest
{
    [MaxLength(Message.MaxTextLength)]
    public string? Text { get; set; }
}