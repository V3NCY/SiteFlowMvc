namespace SiteFlow.Models;

public enum RequestStatus { Waiting, InContact, ForDesigner, ForAdmin, NeedsReview, QA, Online, Denied, Error, NeedsAttention, ReadyToLaunch }
public enum WebsiteStatus { Setup, Healthy, Warning, Critical, Maintenance, ReadyToLaunch }
public enum IncidentSeverity { Info, Warning, Critical }
public enum IncidentStatus { Open, Investigating, Resolved, Ignored }
public enum WorkPriority { Low, Normal, High, Critical }
public enum WorkStatus { Queued, InProgress, Blocked, Done }
public enum ContentStatus { Draft, Published, Archived }
public enum HandoffStatus { Pending, Accepted, Returned, Completed }
