using AutoMapper;
using TaskFlow.Api.Models.Requests.TimeEntries;
using TaskFlow.Api.Models.Responses.TimeEntries;
using TaskFlow.BusinessLogic.Dtos.TimeEntries;

namespace TaskFlow.Api.Mappers
{
    public class TimeEntryMapper : Profile
    {
        public TimeEntryMapper()
        {
            CreateMap<TimeEntryCreateReq, TimeEntryCreateReqDto>();
            CreateMap<TimeEntryUpdateReq, TimeEntryUpdateReqDto>();
            CreateMap<TimeEntryResDto, TimeEntryRes>();
            CreateMap<TimeEntryUserResDto, TimeEntryUserRes>();
            CreateMap<TimeSummaryResDto, TimeSummaryRes>();
            CreateMap<TimeSummaryUserResDto, TimeSummaryUserRes>();
            CreateMap<TimeEntryLimitsResDto, TimeEntryLimitsRes>();
        }
    }
}
