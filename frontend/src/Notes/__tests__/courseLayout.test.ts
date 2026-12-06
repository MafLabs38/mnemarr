import { defaultPanes } from 'Notes/courseLayout';

const widths = { files: 300, outline: 240 };

describe('defaultPanes', () => {
  it('opens both panels on a wide screen, the menu being open', () => {
    expect(defaultPanes(1742, false, widths)).toEqual({ files: true, outline: true });
    expect(defaultPanes(1440, false, widths)).toEqual({ files: true, outline: true });
  });

  it('opens only the files on a tablet held across, where the note keeps its room', () => {
    expect(defaultPanes(1194, false, widths)).toEqual({ files: true, outline: false });
  });

  it('gives the outline the room the menu took, when the menu is folded', () => {
    expect(defaultPanes(1194, true, widths)).toEqual({ files: true, outline: true });
  });

  it('opens nothing where the note would be left with less than it needs', () => {
    expect(defaultPanes(1000, false, widths)).toEqual({ files: false, outline: false });
    expect(defaultPanes(834, true, widths)).toEqual({ files: false, outline: false });
  });

  it('never opens the outline without the files', () => {
    expect(defaultPanes(900, true, { files: 520, outline: 180 }).outline).toBe(false);
  });

  it('takes the widths the person chose into account', () => {
    expect(defaultPanes(1194, true, { files: 520, outline: 420 })).toEqual({ files: true, outline: false });
  });
});
