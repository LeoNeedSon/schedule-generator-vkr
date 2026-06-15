using System.Collections.Generic;

namespace WebApplication.Models
{
    public class SaveAvailabilityRequest
    {
        public int TeacherId { get; set; }
        public List<AvailabilityDto> Data { get; set; }
    }

    public class AvailabilityDto
    {
        public int Week { get; set; }
        public int Day { get; set; }
        public int Pair { get; set; }
        public int Status { get; set; }
    }
}