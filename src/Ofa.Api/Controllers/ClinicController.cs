using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Ofa.Application.Abstractions;
using Ofa.Application.DTOs;
using Ofa.Common.Models;
using Ofa.Domain.Entities.Tenant;
using Ofa.Domain.Enums;
using Ofa.Infrastructure.Persistence;

namespace Ofa.Api.Controllers;

public sealed record SaveConsultationRequest(
    long? AppointmentId,
    long PatientId,
    long DoctorId,
    DateOnly VisitDate,
    string? VitalsJson,
    string? ChiefComplaint,
    string? ExaminationFindings,
    string? Diagnosis,
    string? DoctorNotes,
    string? Advice,
    string? ReferralNote,
    DateOnly? FollowUpDate,
    decimal RegistrationFee,
    string? DispensedBy,
    List<PrescriptionInput> Prescriptions,
    List<long> TestCatalogIds);

public sealed record PrescriptionInput(long? ItemId, string MedicineName, string? Dosage, string Frequency, int DurationDays, decimal Quantity, string? Instructions);
public sealed record RescheduleAppointmentRequest(DateOnly AppointmentDate, string SlotTime, long? DoctorId, string? Notes);
public sealed record UpdateLabResultRequest(string Status, string? ResultValue, string ResultFlag, string? TechnicianRemarks, string? PerformedBy = null);
public sealed record BillConsultationRequest(string PaymentMode = "Cash", decimal? ConsultationFeeOverride = null, decimal? RegistrationFeeOverride = null, string? DispensedBy = null);

[ApiController]
[Route("api/clinic")]
[Authorize]
public sealed class ClinicController : ControllerBase
{
    private readonly TenantDbContext _db;
    private readonly ITransactionService _txService;
    private readonly ITenantContext _tenantContext;

    public ClinicController(TenantDbContext db, ITransactionService txService, ITenantContext tenantContext)
    {
        _db = db;
        _txService = txService;
        _tenantContext = tenantContext;
    }

    // ---------------- DOCTORS ----------------
    [HttpGet("doctors")]
    public async Task<ActionResult<ApiResponse<object>>> GetDoctors(CancellationToken ct)
        => Ok(ApiResponse<object>.Ok(await _db.ClinicDoctors.AsNoTracking().OrderBy(d => d.Name).ToListAsync(ct)));

    [HttpPost("doctors")]
    public async Task<ActionResult<ApiResponse<ClinicDoctor>>> SaveDoctor([FromBody] ClinicDoctor req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Doctor name is required.");
        var entity = req.Id > 0
            ? await _db.ClinicDoctors.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Doctor not found.")
            : new ClinicDoctor();
        if (req.Id == 0) _db.ClinicDoctors.Add(entity);
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"DR-{DateTime.UtcNow.Ticks % 10000:D4}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.Specialization = req.Specialization.Trim();
        entity.ConsultationFee = req.ConsultationFee;
        entity.RegistrationFee = req.RegistrationFee;
        entity.WorkingDays = string.IsNullOrWhiteSpace(req.WorkingDays) ? "Mon,Tue,Wed,Thu,Fri,Sat" : req.WorkingDays.Trim();
        entity.StartTime = string.IsNullOrWhiteSpace(req.StartTime) ? "09:00" : req.StartTime.Trim();
        entity.EndTime = string.IsNullOrWhiteSpace(req.EndTime) ? "17:00" : req.EndTime.Trim();
        entity.SlotMinutes = req.SlotMinutes > 0 ? req.SlotMinutes : 15;
        entity.Phone = req.Phone?.Trim();
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicDoctor>.Ok(entity, "Doctor saved."));
    }

    [HttpGet("doctors/{id:long}/slots")]
    public async Task<ActionResult<ApiResponse<object>>> GetDoctorSlots(long id, [FromQuery] DateOnly date, CancellationToken ct)
    {
        var doc = await _db.ClinicDoctors.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct)
            ?? throw new InvalidOperationException("Doctor not found.");
        var booked = await _db.ClinicAppointments.AsNoTracking()
            .Where(a => a.DoctorId == id && a.AppointmentDate == date && a.Status != "Cancelled")
            .Select(a => a.SlotTime)
            .ToListAsync(ct);
        var bookedSet = new HashSet<string>(booked, StringComparer.OrdinalIgnoreCase);

        if (!TimeOnly.TryParse(doc.StartTime, out var start)) start = new TimeOnly(9, 0);
        if (!TimeOnly.TryParse(doc.EndTime, out var end)) end = new TimeOnly(17, 0);
        var step = Math.Max(5, Math.Min(120, doc.SlotMinutes));

        var slots = new List<object>();
        for (var cur = start; cur < end; cur = cur.AddMinutes(step))
        {
            var label = cur.ToString("HH:mm");
            slots.Add(new { time = label, isBooked = bookedSet.Contains(label) });
        }
        return Ok(ApiResponse<object>.Ok(slots));
    }

    // ---------------- PATIENTS & HISTORY ----------------
    [HttpGet("patients")]
    public async Task<ActionResult<ApiResponse<object>>> GetPatients(CancellationToken ct)
        => Ok(ApiResponse<object>.Ok(await _db.ClinicPatients.AsNoTracking().OrderByDescending(p => p.Id).ToListAsync(ct)));

    [HttpPost("patients")]
    public async Task<ActionResult<ApiResponse<ClinicPatient>>> SavePatient([FromBody] ClinicPatient req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Patient name is required.");
        var entity = req.Id > 0
            ? await _db.ClinicPatients.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Patient not found.")
            : new ClinicPatient();
        if (req.Id == 0) _db.ClinicPatients.Add(entity);

        entity.PatientCode = string.IsNullOrWhiteSpace(req.PatientCode) ? $"PAT-{DateTime.UtcNow.Ticks % 100000:D5}" : req.PatientCode.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.Phone = req.Phone?.Trim();
        entity.Gender = req.Gender;
        entity.DateOfBirth = req.DateOfBirth;
        entity.BloodGroup = req.BloodGroup?.Trim();
        entity.Allergies = req.Allergies?.Trim();
        entity.ChronicConditions = req.ChronicConditions?.Trim();
        entity.EmergencyContact = req.EmergencyContact?.Trim();

        // Auto-create linked Customer if missing so clinic bills flow into Accounting
        if (!entity.LinkedCustomerId.HasValue || entity.LinkedCustomerId == 0)
        {
            var cust = new Customer
            {
                BranchId = 1,
                Code = entity.PatientCode,
                Name = entity.Name,
                Phone = entity.Phone,
                StateCode = "32",
                IsActive = true
            };
            _db.Customers.Add(cust);
            await _db.SaveChangesAsync(ct);
            entity.LinkedCustomerId = cust.Id;
        }

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicPatient>.Ok(entity, "Patient saved."));
    }

    [HttpGet("patients/{id:long}/history")]
    public async Task<ActionResult<ApiResponse<object>>> GetPatientHistory(long id, CancellationToken ct)
    {
        var patient = await _db.ClinicPatients.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new InvalidOperationException("Patient not found.");
        var appointments = await _db.ClinicAppointments.AsNoTracking().Where(a => a.PatientId == id).OrderByDescending(a => a.AppointmentDate).ToListAsync(ct);
        var consultations = await _db.ClinicConsultations.AsNoTracking().Where(c => c.PatientId == id).OrderByDescending(c => c.VisitDate).ThenByDescending(c => c.Id).ToListAsync(ct);
        var consultIds = consultations.Select(c => c.Id).ToList();
        var prescriptions = await _db.ClinicPrescriptionItems.AsNoTracking().Where(p => consultIds.Contains(p.ConsultationId)).ToListAsync(ct);
        var labOrders = await _db.ClinicLabOrders.AsNoTracking().Where(l => l.PatientId == id).OrderByDescending(l => l.Id).ToListAsync(ct);

        return Ok(ApiResponse<object>.Ok(new { patient, appointments, consultations, prescriptions, labOrders }));
    }

    // ---------------- APPOINTMENTS & CALENDAR ----------------
    [HttpGet("appointments")]
    public async Task<ActionResult<ApiResponse<object>>> GetAppointments([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] long? doctorId, CancellationToken ct)
    {
        var q = _db.ClinicAppointments.AsNoTracking().AsQueryable();
        if (from.HasValue) q = q.Where(a => a.AppointmentDate >= from.Value);
        if (to.HasValue) q = q.Where(a => a.AppointmentDate <= to.Value);
        if (doctorId.HasValue) q = q.Where(a => a.DoctorId == doctorId.Value);
        var list = await q.OrderBy(a => a.AppointmentDate).ThenBy(a => a.SlotTime).ToListAsync(ct);
        return Ok(ApiResponse<object>.Ok(list));
    }

    [HttpPost("appointments")]
    public async Task<ActionResult<ApiResponse<ClinicAppointment>>> CreateAppointment([FromBody] ClinicAppointment req, CancellationToken ct)
    {
        if (req.PatientId <= 0 || req.DoctorId <= 0) throw new InvalidOperationException("Patient and Doctor are required.");
        var appt = new ClinicAppointment
        {
            AppointmentNumber = $"APT-{DateTime.UtcNow.Ticks % 100000:D5}",
            PatientId = req.PatientId,
            DoctorId = req.DoctorId,
            AppointmentDate = req.AppointmentDate,
            SlotTime = string.IsNullOrWhiteSpace(req.SlotTime) ? "10:00" : req.SlotTime,
            Status = "Scheduled",
            Reason = req.Reason?.Trim(),
            Notes = req.Notes?.Trim()
        };
        _db.ClinicAppointments.Add(appt);
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicAppointment>.Ok(appt, "Appointment booked."));
    }

    [HttpPut("appointments/{id:long}/reschedule")]
    public async Task<ActionResult<ApiResponse<ClinicAppointment>>> RescheduleAppointment(long id, [FromBody] RescheduleAppointmentRequest req, CancellationToken ct)
    {
        var appt = await _db.ClinicAppointments.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new InvalidOperationException("Appointment not found.");
        appt.AppointmentDate = req.AppointmentDate;
        appt.SlotTime = req.SlotTime;
        if (req.DoctorId.HasValue && req.DoctorId.Value > 0) appt.DoctorId = req.DoctorId.Value;
        if (req.Notes is not null) appt.Notes = req.Notes;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicAppointment>.Ok(appt, "Appointment rescheduled."));
    }

    [HttpPut("appointments/{id:long}/status")]
    public async Task<ActionResult<ApiResponse<ClinicAppointment>>> UpdateAppointmentStatus(long id, [FromQuery] string status, CancellationToken ct)
    {
        var appt = await _db.ClinicAppointments.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new InvalidOperationException("Appointment not found.");
        appt.Status = status;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicAppointment>.Ok(appt, $"Appointment marked {status}."));
    }

    // ---------------- CONSULTATIONS, RX & BILLING ----------------
    [HttpGet("consultations")]
    public async Task<ActionResult<ApiResponse<object>>> GetConsultations(CancellationToken ct)
        => Ok(ApiResponse<object>.Ok(await _db.ClinicConsultations.AsNoTracking().OrderByDescending(c => c.Id).Take(200).ToListAsync(ct)));

    [HttpPost("consultations")]
    public async Task<ActionResult<ApiResponse<ClinicConsultation>>> SaveConsultation([FromBody] SaveConsultationRequest req, CancellationToken ct)
    {
        var consult = new ClinicConsultation
        {
            AppointmentId = req.AppointmentId,
            PatientId = req.PatientId,
            DoctorId = req.DoctorId,
            VisitDate = req.VisitDate,
            VitalsJson = req.VitalsJson,
            ChiefComplaint = req.ChiefComplaint?.Trim(),
            ExaminationFindings = req.ExaminationFindings?.Trim(),
            Diagnosis = req.Diagnosis?.Trim(),
            DoctorNotes = req.DoctorNotes?.Trim(),
            Advice = req.Advice?.Trim(),
            ReferralNote = req.ReferralNote?.Trim(),
            FollowUpDate = req.FollowUpDate,
            RegistrationFee = req.RegistrationFee,
            DispensedBy = req.DispensedBy?.Trim(),
            DispensedAtUtc = !string.IsNullOrWhiteSpace(req.DispensedBy) ? DateTime.UtcNow : null
        };
        _db.ClinicConsultations.Add(consult);
        await _db.SaveChangesAsync(ct);

        foreach (var rx in req.Prescriptions ?? [])
        {
            _db.ClinicPrescriptionItems.Add(new ClinicPrescriptionItem
            {
                ConsultationId = consult.Id,
                ItemId = rx.ItemId,
                MedicineName = rx.MedicineName,
                Dosage = rx.Dosage,
                Frequency = rx.Frequency,
                DurationDays = rx.DurationDays,
                Quantity = rx.Quantity > 0 ? rx.Quantity : 1m,
                Instructions = rx.Instructions
            });
        }

        if (req.TestCatalogIds is { Count: > 0 })
        {
            var tests = await _db.ClinicTestsCatalog.Where(t => req.TestCatalogIds.Contains(t.Id)).ToListAsync(ct);
            foreach (var t in tests)
            {
                _db.ClinicLabOrders.Add(new ClinicLabOrder
                {
                    ConsultationId = consult.Id,
                    PatientId = req.PatientId,
                    TestCatalogId = t.Id,
                    TestName = t.Name,
                    Status = "Ordered"
                });
            }
        }

        if (req.AppointmentId.HasValue)
        {
            var appt = await _db.ClinicAppointments.FirstOrDefaultAsync(a => a.Id == req.AppointmentId.Value, ct);
            if (appt is not null) appt.Status = "Completed";
        }

        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicConsultation>.Ok(consult, "Consultation, Prescription & Lab Orders saved."));
    }

    [HttpPost("consultations/{id:long}/bill")]
    public async Task<ActionResult<ApiResponse<object>>> BillConsultation(long id, [FromBody] BillConsultationRequest req, CancellationToken ct)
    {
        var consult = await _db.ClinicConsultations.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new InvalidOperationException("Consultation not found.");
        if (consult.BilledInvoiceId.HasValue)
            throw new InvalidOperationException("This consultation is already billed.");

        var patient = await _db.ClinicPatients.FirstOrDefaultAsync(p => p.Id == consult.PatientId, ct)
            ?? throw new InvalidOperationException("Patient not found.");
        var doctor = await _db.ClinicDoctors.FirstOrDefaultAsync(d => d.Id == consult.DoctorId, ct);

        var customerId = patient.LinkedCustomerId ?? await _db.Customers.Select(c => c.Id).FirstOrDefaultAsync(ct);
        if (customerId == 0) throw new InvalidOperationException("No linked customer found for billing.");

        var defBranch = await _db.Branches.Select(b => b.Id).FirstOrDefaultAsync(ct);
        if (defBranch == 0) defBranch = 1;
        var defGodown = await _db.Godowns.Select(g => g.Id).FirstOrDefaultAsync(ct);
        if (defGodown == 0) defGodown = 1;
        var defDoc = await _db.DocumentTypes.Where(d => d.TransactionKind == DocumentTransactionKind.Sales).Select(d => d.Id).FirstOrDefaultAsync(ct);
        if (defDoc == 0) defDoc = 1;
        var defFy = await _db.FinancialYears.Where(f => f.IsCurrent).Select(f => f.Id).FirstOrDefaultAsync(ct);
        if (defFy == 0) defFy = 1;

        var lines = new List<SalesLineInput>();
        var rxItems = await _db.ClinicPrescriptionItems.Where(r => r.ConsultationId == id && r.ItemId.HasValue && r.ItemId > 0).ToListAsync(ct);
        foreach (var rx in rxItems)
        {
            var it = await _db.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == rx.ItemId!.Value, ct);
            if (it is not null)
                lines.Add(new SalesLineInput(it.Id, defGodown, null, rx.Quantity, 0m, it.SalesRate, 0m));
        }

        var labOrders = await _db.ClinicLabOrders.Where(l => l.ConsultationId == id).ToListAsync(ct);
        var labTestIds = labOrders.Select(l => l.TestCatalogId).ToList();
        var labTests = await _db.ClinicTestsCatalog.AsNoTracking().Where(t => labTestIds.Contains(t.Id)).ToListAsync(ct);
        decimal labTotal = 0m;
        foreach (var lt in labTests)
        {
            if (lt.LinkedItemId.HasValue && lt.LinkedItemId > 0)
            {
                lines.Add(new SalesLineInput(lt.LinkedItemId.Value, defGodown, null, 1m, 0m, lt.Price, 0m));
            }
            else
            {
                labTotal += lt.Price;
            }
        }

        var fee = (req.ConsultationFeeOverride ?? doctor?.ConsultationFee ?? 300m) + (req.RegistrationFeeOverride ?? consult.RegistrationFee);
        if (!string.IsNullOrWhiteSpace(req.DispensedBy))
        {
            consult.DispensedBy = req.DispensedBy.Trim();
            consult.DispensedAtUtc = DateTime.UtcNow;
        }
        if (lines.Count == 0)
        {
            var fallbackItem = await _db.Items.AsNoTracking().FirstOrDefaultAsync(ct)
                ?? throw new InvalidOperationException("Create at least 1 service/consultation item in Item Master before billing.");
            lines.Add(new SalesLineInput(fallbackItem.Id, defGodown, null, 1m, 0m, fee + labTotal, 0m));
            fee = 0m;
            labTotal = 0m;
        }

        var inv = await _txService.CreateSalesAsync(new CreateSalesRequest(
            defBranch, defDoc, defFy, null, false, DateOnly.FromDateTime(DateTime.Today),
            customerId, defGodown, null, req.PaymentMode, null, fee + labTotal, 0m, false,
            $"Clinic Bill · Dr. {doctor?.Name ?? ""} · Patient {patient.Name}", lines),
            _tenantContext.UserId ?? 0, ct);

        consult.BilledInvoiceId = inv.Id;
        await _db.SaveChangesAsync(ct);

        return Ok(ApiResponse<object>.Ok(new { invoiceId = inv.Id, invoiceNumber = inv.InvoiceNumber, grandTotal = inv.GrandTotal }, $"Clinic Invoice {inv.InvoiceNumber} posted to Accounts."));
    }

    // ---------------- LAB TESTS & RESULTS ----------------
    [HttpGet("tests")]
    public async Task<ActionResult<ApiResponse<object>>> GetTests(CancellationToken ct)
        => Ok(ApiResponse<object>.Ok(await _db.ClinicTestsCatalog.AsNoTracking().OrderBy(t => t.Category).ThenBy(t => t.Name).ToListAsync(ct)));

    [HttpPost("tests")]
    public async Task<ActionResult<ApiResponse<ClinicTestCatalog>>> SaveTest([FromBody] ClinicTestCatalog req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) throw new InvalidOperationException("Test name is required.");
        var entity = req.Id > 0
            ? await _db.ClinicTestsCatalog.FirstOrDefaultAsync(x => x.Id == req.Id, ct) ?? throw new InvalidOperationException("Test not found.")
            : new ClinicTestCatalog();
        if (req.Id == 0) _db.ClinicTestsCatalog.Add(entity);
        entity.Code = string.IsNullOrWhiteSpace(req.Code) ? $"TST-{DateTime.UtcNow.Ticks % 10000:D4}" : req.Code.Trim().ToUpperInvariant();
        entity.Name = req.Name.Trim();
        entity.Category = req.Category;
        entity.SampleType = req.SampleType;
        entity.NormalRange = req.NormalRange;
        entity.Unit = req.Unit;
        entity.Price = req.Price;
        entity.LinkedItemId = req.LinkedItemId;
        entity.IsActive = req.IsActive;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicTestCatalog>.Ok(entity, "Lab test saved."));
    }

    [HttpGet("lab-orders")]
    public async Task<ActionResult<ApiResponse<object>>> GetLabOrders(CancellationToken ct)
        => Ok(ApiResponse<object>.Ok(await _db.ClinicLabOrders.AsNoTracking().OrderByDescending(l => l.Id).Take(300).ToListAsync(ct)));

    [HttpPost("lab-orders/{id:long}/result")]
    public async Task<ActionResult<ApiResponse<ClinicLabOrder>>> UpdateLabResult(long id, [FromBody] UpdateLabResultRequest req, CancellationToken ct)
    {
        var order = await _db.ClinicLabOrders.FirstOrDefaultAsync(l => l.Id == id, ct)
            ?? throw new InvalidOperationException("Lab order not found.");
        order.Status = req.Status;
        order.ResultValue = req.ResultValue;
        order.ResultFlag = req.ResultFlag;
        order.TechnicianRemarks = req.TechnicianRemarks;
        if (!string.IsNullOrWhiteSpace(req.PerformedBy)) order.PerformedBy = req.PerformedBy.Trim();
        if (req.Status == "Completed") order.TestedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(ApiResponse<ClinicLabOrder>.Ok(order, "Lab result updated."));
    }
}
