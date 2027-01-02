using Ofa.Domain.Common;

namespace Ofa.Domain.Entities.Tenant;

public sealed class ClinicDoctor : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Specialization { get; set; } = "General Physician";
    public decimal ConsultationFee { get; set; } = 300m;
    public decimal RegistrationFee { get; set; } = 50m;
    public string WorkingDays { get; set; } = "Mon,Tue,Wed,Thu,Fri,Sat";
    public string StartTime { get; set; } = "09:00";
    public string EndTime { get; set; } = "17:00";
    public int SlotMinutes { get; set; } = 15;
    public string? Phone { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ClinicPatient : BaseEntity
{
    public string PatientCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Phone { get; set; }
    public string Gender { get; set; } = "Male";
    public DateOnly? DateOfBirth { get; set; }
    public string? BloodGroup { get; set; }
    public string? Allergies { get; set; }
    public string? ChronicConditions { get; set; }
    public string? EmergencyContact { get; set; }
    public long? LinkedCustomerId { get; set; }
}

public sealed class ClinicAppointment : BaseEntity
{
    public string AppointmentNumber { get; set; } = string.Empty;
    public long PatientId { get; set; }
    public long DoctorId { get; set; }
    public DateOnly AppointmentDate { get; set; }
    public string SlotTime { get; set; } = "10:00";
    public string Status { get; set; } = "Scheduled"; // Scheduled | CheckedIn | InConsultation | Completed | Cancelled
    public string? Reason { get; set; }
    public string? Notes { get; set; }
}

public sealed class ClinicConsultation : BaseEntity
{
    public long? AppointmentId { get; set; }
    public long PatientId { get; set; }
    public long DoctorId { get; set; }
    public DateOnly VisitDate { get; set; }
    public string? VitalsJson { get; set; }
    public string? ChiefComplaint { get; set; }
    public string? ExaminationFindings { get; set; }
    public string? Diagnosis { get; set; }
    public string? DoctorNotes { get; set; }
    public string? Advice { get; set; }
    public string? ReferralNote { get; set; }
    public DateOnly? FollowUpDate { get; set; }
    public decimal RegistrationFee { get; set; }
    public string? DispensedBy { get; set; }
    public DateTime? DispensedAtUtc { get; set; }
    public long? BilledInvoiceId { get; set; }
}

public sealed class ClinicPrescriptionItem : BaseEntity
{
    public long ConsultationId { get; set; }
    public long? ItemId { get; set; }
    public string MedicineName { get; set; } = string.Empty;
    public string? Dosage { get; set; }
    public string Frequency { get; set; } = "1-0-1";
    public int DurationDays { get; set; } = 5;
    public decimal Quantity { get; set; } = 1m;
    public string? Instructions { get; set; }
}

public sealed class ClinicTestCatalog : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Blood Check"; // Blood Check | Imaging / Scan | Cardiac | Urine
    public string SampleType { get; set; } = "Blood";
    public string? NormalRange { get; set; }
    public string? Unit { get; set; }
    public decimal Price { get; set; }
    public long? LinkedItemId { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ClinicLabOrder : BaseEntity
{
    public long ConsultationId { get; set; }
    public long PatientId { get; set; }
    public long TestCatalogId { get; set; }
    public string TestName { get; set; } = string.Empty;
    public string Status { get; set; } = "Ordered"; // Ordered | SampleCollected | Completed
    public string? ResultValue { get; set; }
    public string ResultFlag { get; set; } = "Normal"; // Normal | High | Low
    public string? TechnicianRemarks { get; set; }
    public string? PerformedBy { get; set; }
    public DateTime? TestedAtUtc { get; set; }
}
