using System.ComponentModel.DataAnnotations;
using Notes.API.Services;

namespace Notes.API.Models.Requests.Account;

public class NoticesReadRequest
{
    [MaxLength(NoticeService.MaxNotices * 2)]
    public required uint[] Ids { get; set; }
}