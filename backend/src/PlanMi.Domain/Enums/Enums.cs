namespace PlanMi.Domain.Enums;

public enum UserRole { SuperAdmin = 1, ClinicAdmin = 2, Dentist = 3, Receptionist = 4 }

public enum ClinicStatus { Active = 1, Suspended = 2 }

/// <summary>Faz 1'de yalnızca Dental. İleride başka klinik türleri eklenebilir.</summary>
public enum ClinicType { Dental = 1 }

public enum Language { Tr = 1, En = 2 }

public enum TimeOffType { Leave = 1, Holiday = 2, Other = 3 }

public enum ReservedBlockType { Emergency = 1 }
