import React from 'react';
import Link from '@docusaurus/Link';
import videos from '@site/src/data/videos.json';
import videoChapters from '@site/src/data/video-chapters.json';
import styles from './styles.module.css';

/**
 * A video from the CrestApps YouTube channel, embedded through YouTube's privacy-enhanced domain, which sets no
 * cookies until the reader plays it. Videos are kept on YouTube rather than in the repository, so cloning it does
 * not download every video.
 *
 * Usage: <YouTube video="ai-profile-builder" title="Video overview of the AI Profile Builder" />
 * `video` names a video of the CrestApps.Videos repository; its YouTube id is read from src/data/videos.json, which
 * that repository's publish workflow updates through a pull request whenever a video, or a new version of it, is
 * published. Until then the component renders nothing, so a page can embed a video before it is published.
 *
 * `id` takes a YouTube id directly. Add start and end, in seconds, to play one chapter of a longer video:
 * <YouTube video="ai-profile-builder" title="..." start={99} end={146} />
 *
 * Under the player, the video's chapters (from src/data/video-chapters.json, written by the same workflow) are listed
 * with a link to its page and transcript, so the words of the video are on the page for the search. An embed of one
 * chapter (start and end) lists the chapters it plays. chapters={false} hides the list.
 */
export default function YouTube({video, id, title, start, end, chapters = true}) {
  const videoId = id || videos[video];

  if (!videoId) {
    return null;
  }

  const parameters = new URLSearchParams({rel: '0'});

  if (start) {
    parameters.set('start', String(start));
  }

  if (end) {
    parameters.set('end', String(end));
  }

  const details = chapters && video ? videoChapters[video] : null;
  const shown = (details?.chapters ?? []).filter(
    (chapter) => (!start || chapter.start >= start) && (!end || chapter.start < end),
  );

  return (
    <>
      <div className={styles.video}>
        <iframe
          src={`https://www.youtube-nocookie.com/embed/${videoId}?${parameters}`}
          title={title}
          loading="lazy"
          allow="accelerometer; clipboard-write; encrypted-media; gyroscope; picture-in-picture; web-share"
          referrerPolicy="strict-origin-when-cross-origin"
          allowFullScreen
        />
      </div>
      {details && (
        <details className={styles.chapters}>
          <summary>{shown.length > 0 ? 'In this video' : 'About this video'}</summary>
          {shown.length > 0 && (
            <ol>
              {shown.map((chapter) => (
                <li key={chapter.start}>
                  <span className={styles.time}>{formatTime(chapter.start)}</span>
                  {chapter.anchor ? <Link to={`${details.page}#${chapter.anchor}`}>{chapter.title}</Link> : chapter.title}
                </li>
              ))}
            </ol>
          )}
          <Link to={details.page}>Chapters and full transcript</Link>
        </details>
      )}
    </>
  );
}

function formatTime(seconds) {
  return `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`;
}
