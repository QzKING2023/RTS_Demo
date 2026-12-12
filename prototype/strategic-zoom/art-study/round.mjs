export const coast = process.argv.includes('--coast');
export const keys = coast ? 'AXYB' : 'OABC';
export const out = new URL(
  coast ? '../../../Builds/CoastStudy/' : '../../../Builds/ArtStudy/',
  import.meta.url,
);
