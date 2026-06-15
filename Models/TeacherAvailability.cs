using WebApplication.Models.DbGenerated;

namespace WebApplication.Models
{
    public class TeacherAvailability
    {
        public int Id { get; set; }
        public int TeacherId { get; set; }
        public int Week { get; set; }
        public int Day { get; set; }
        public int Pair { get; set; }
        public int Status { get; set; }
        public Teacher Teacher { get; set; }
    }
}