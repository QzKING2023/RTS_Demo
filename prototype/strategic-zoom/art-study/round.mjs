export const rockStudy = process.argv.includes('--rock');
export const coast = rockStudy || process.argv.includes('--coast');
export const keys = rockStudy ? 'ASWM' : coast ? 'AXYB' : 'OABC';
export const out = new URL(
  rockStudy?'../../../Builds/RockStudy/':coast ? '../../../Builds/CoastStudy/' : '../../../Builds/ArtStudy/',
  import.meta.url,
);
